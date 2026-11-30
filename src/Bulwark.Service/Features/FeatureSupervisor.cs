using System.Threading.Channels;

using Bulwark.Contracts;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Service.Ipc;
using Bulwark.Service.Safety;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using FeatureMode = Bulwark.Core.Safety.FeatureMode;
using FeatureState = Bulwark.Core.Features.FeatureState;

namespace Bulwark.Service.Features;

/// <summary>
/// 功能宿主（ADR-0009 §1.2）：按有效模式启动 / 停止每个运行体，故障时退避重启。
/// 所有状态只在单个循环中修改；事件处理函数、运行体退出、退避计时器都只写入一个容量为 1 的信号通道。
/// </summary>
internal sealed partial class FeatureSupervisor : BackgroundService
{
    internal const int MaxConsecutiveFailures = 5;
    internal const string RetryingError = "运行时发生错误，正在重试";
    internal const string GaveUpError = "连续失败 5 次，已停止，请重新启动该功能";

    internal static readonly TimeSpan[] Backoff =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
    ];

    internal static readonly TimeSpan HealthyRunDuration = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private readonly IFeatureModeConfiguration _configuration;
    private readonly SafetyRuntime _safety;
    private readonly INotificationPublisher _notifications;
    private readonly TimeProvider _time;
    private readonly ILogger<FeatureSupervisor> _logger;
    private readonly Channel<bool> _signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    private readonly Lock _sync = new();
    private readonly List<Slot> _slots;
    private readonly int _runnerCount;
    private IReadOnlyList<FeatureStatus> _lastPublished = [];
    private CancellationToken _stoppingToken;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FeatureSupervisor(
        FeatureRegistry registry,
        IFeatureModeConfiguration configuration,
        SafetyRuntime safety,
        INotificationPublisher notifications,
        TimeProvider timeProvider,
        ILogger<FeatureSupervisor> logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _configuration = configuration;
        _safety = safety;
        _notifications = notifications;
        _time = timeProvider;
        _logger = logger;
        _slots = [.. registry.Descriptors.Select(d => new Slot(d, registry.FindRunner(d.Id)))];
        _runnerCount = _slots.Count(s => s.Runner is not null);
    }

    /// <summary>
    /// ExecuteAsync 已开始（已订阅变化并记录启动日志）。.NET 10 的 BackgroundService 在后台任务上运行整个 ExecuteAsync，
    /// 宿主 StartAsync 返回时它不一定已经开始；测试用它等待。
    /// </summary>
    internal Task Started => _started.Task;

    public IReadOnlyList<FeatureStatus> GetStatuses()
    {
        lock (_sync)
        {
            return [.. _slots.Select(ToStatus)];
        }
    }

    /// <summary>清零连续失败计数并重新评估。有效模式为 Disabled → <see cref="InvalidOperationException"/>。</summary>
    public Task RestartAsync(FeatureId feature, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var slot = _slots.Find(s => s.Descriptor.Id == feature)
                ?? throw new ArgumentException($"Feature '{feature}' is not registered.", nameof(feature));
            if (_safety.Modes.GetEffectiveMode(feature) == FeatureMode.Disabled)
            {
                throw new InvalidOperationException($"Feature '{feature}' is disabled.");
            }

            slot.ConsecutiveFailures = 0;
            slot.LastError = null;
            slot.NextRetryAt = null;
            CancelRetry(slot);
        }

        LogRestartRequested(feature.Value);
        Signal();
        return Task.CompletedTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stoppingToken = stoppingToken;
        var state = _safety.State;
        state.Changed += OnSafetyChanged;
        _configuration.Changed += OnConfigurationChanged;
        LogStarted(_slots.Count, _runnerCount);
        _started.TrySetResult();

        try
        {
            Signal();
            while (await _signals.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
            {
                _signals.Reader.TryRead(out _);
                EvaluateAndPublish();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 服务停止
        }
        finally
        {
            state.Changed -= OnSafetyChanged;
            _configuration.Changed -= OnConfigurationChanged;
            await StopAllAsync().ConfigureAwait(false);
        }
    }

    // 功能宿主是 ADR-0006 §2 的边界：一次评估失败只记录，下一个信号再试
    private void EvaluateAndPublish()
    {
        try
        {
            IReadOnlyList<FeatureStatus> statuses;
            lock (_sync)
            {
                var now = _time.GetUtcNow();
                foreach (var slot in _slots)
                {
                    Evaluate(slot, now);
                }

                statuses = [.. _slots.Select(ToStatus)];
            }

            if (!statuses.SequenceEqual(_lastPublished))
            {
                _lastPublished = statuses;
                _notifications.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
            }
        }
        catch (Exception ex)
        {
            LogEvaluationFailed(ex);
        }
    }

    private void Evaluate(Slot slot, DateTimeOffset now)
    {
        var id = slot.Descriptor.Id;
        var mode = _safety.Modes.GetEffectiveMode(id);
        if (slot.Runner is not { } runner)
        {
            return;
        }

        if (slot.Run is { IsCompleted: true } finished)
        {
            CollectFinished(slot, finished, now);
        }

        if (mode == FeatureMode.Disabled)
        {
            CancelRetry(slot);
            slot.NextRetryAt = null;
            if (slot.Run is { } active)
            {
                RequestStop(slot, active);
            }
            else
            {
                slot.State = FeatureState.Disabled;
                if (slot.ConsecutiveFailures < MaxConsecutiveFailures)
                {
                    slot.LastError = null;
                }
            }

            return;
        }

        if (slot.Run is not null)
        {
            // 仍在停止中（之前变为 Disabled）：等它退出后再按新模式启动
            if (slot.StopRequested)
            {
                slot.State = FeatureState.Stopping;
                return;
            }

            slot.State = FeatureState.Running;
            if (slot.ConsecutiveFailures > 0 && _time.GetElapsedTime(slot.StartedAt) >= HealthyRunDuration)
            {
                slot.ConsecutiveFailures = 0;
            }

            return;
        }

        if (slot.ConsecutiveFailures >= MaxConsecutiveFailures)
        {
            slot.State = FeatureState.Faulted;
            slot.LastError = GaveUpError;
            slot.NextRetryAt = null;
            return;
        }

        if (slot.NextRetryAt is { } retryAt && now < retryAt)
        {
            slot.State = FeatureState.Faulted;
            return;
        }

        Start(slot, runner);
    }

    private void CollectFinished(Slot slot, Task finished, DateTimeOffset now)
    {
        var requested = slot.StopRequested;
        var ranFor = _time.GetElapsedTime(slot.StartedAt);
        slot.Run = null;
        slot.StopRequested = false;
        slot.RunCts?.Dispose();
        slot.RunCts = null;

        var exception = finished.Exception?.GetBaseException();
        if (requested)
        {
            if (exception is not null and not OperationCanceledException)
            {
                LogStopFaulted(exception, slot.Descriptor.Id.Value);
            }

            LogStopped(slot.Descriptor.Id.Value);
            return;
        }

        // 未经取消就退出（包括正常返回）视为故障（ADR-0009 §1.2）
        if (ranFor >= HealthyRunDuration)
        {
            slot.ConsecutiveFailures = 0;
        }

        slot.ConsecutiveFailures++;
        if (exception is not null)
        {
            LogRunnerFailed(exception, slot.Descriptor.Id.Value, slot.ConsecutiveFailures);
        }
        else
        {
            LogRunnerReturned(slot.Descriptor.Id.Value, slot.ConsecutiveFailures);
        }

        slot.State = FeatureState.Faulted;
        if (slot.ConsecutiveFailures >= MaxConsecutiveFailures)
        {
            slot.LastError = GaveUpError;
            slot.NextRetryAt = null;
            LogGaveUp(slot.Descriptor.Id.Value, slot.ConsecutiveFailures);
            return;
        }

        var delay = Backoff[slot.ConsecutiveFailures - 1];
        slot.LastError = RetryingError;
        slot.NextRetryAt = now + delay;
        slot.RetryCts = CancellationTokenSource.CreateLinkedTokenSource(_stoppingToken);
        _ = SignalAfterAsync(delay, slot.RetryCts.Token);
    }

    private void Start(Slot slot, IFeature runner)
    {
        CancelRetry(slot);
        slot.RunCts = CancellationTokenSource.CreateLinkedTokenSource(_stoppingToken);
        slot.StartedAt = _time.GetTimestamp();
        slot.State = FeatureState.Running;
        slot.LastError = null;
        slot.NextRetryAt = null;

        var token = slot.RunCts.Token;
        LogStarting(slot.Descriptor.Id.Value);
        var run = Task.Run(() => runner.RunAsync(token), CancellationToken.None);
        slot.Run = run;
        _ = run.ContinueWith(_ => Signal(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        // 有失败记录时，运行满 10 分钟后再评估一次，把计数清零
        if (slot.ConsecutiveFailures > 0)
        {
            _ = SignalAfterAsync(HealthyRunDuration, token);
        }
    }

    private void RequestStop(Slot slot, Task run)
    {
        slot.State = FeatureState.Stopping;
        if (slot.StopRequested)
        {
            return;
        }

        slot.StopRequested = true;
        LogStopping(slot.Descriptor.Id.Value);
        slot.RunCts?.Cancel();
        _ = WarnIfNotStoppedAsync(run, slot.Descriptor.Id);
    }

    // 超时只记录并放弃等待；状态保持 Stopping，运行体退出后由下一次评估收回
    private async Task WarnIfNotStoppedAsync(Task run, FeatureId feature)
    {
        var timeout = Task.Delay(StopTimeout, _time, _stoppingToken);
        var completed = await Task.WhenAny(run, timeout).ConfigureAwait(false);
        if (completed != run && !_stoppingToken.IsCancellationRequested)
        {
            LogStopTimedOut(feature.Value, StopTimeout.TotalSeconds);
        }
    }

    private async Task SignalAfterAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, _time, cancellationToken).ConfigureAwait(false);
            Signal();
        }
        catch (OperationCanceledException)
        {
            // 重试被取消（功能被禁用、管理员重新启动或服务停止）
        }
    }

    private async Task StopAllAsync()
    {
        List<Task> running;
        lock (_sync)
        {
            running = [];
            foreach (var slot in _slots)
            {
                CancelRetry(slot);
                if (slot.Run is { } run)
                {
                    slot.StopRequested = true;
                    slot.RunCts?.Cancel();
                    running.Add(run);
                }
            }
        }

        if (running.Count == 0)
        {
            return;
        }

        var all = Task.WhenAll(running);
        var completed = await Task.WhenAny(all, Task.Delay(StopTimeout, _time, CancellationToken.None)).ConfigureAwait(false);
        if (completed != all)
        {
            LogShutdownTimedOut(StopTimeout.TotalSeconds);
        }

        // 读取异常，避免成为未观察的任务异常
        _ = all.Exception;
    }

    private static void CancelRetry(Slot slot)
    {
        if (slot.RetryCts is { } retry)
        {
            slot.RetryCts = null;
            retry.Cancel();
            retry.Dispose();
        }
    }

    private FeatureStatus ToStatus(Slot slot)
    {
        var id = slot.Descriptor.Id;
        var effective = _safety.Modes.GetEffectiveMode(id);
        var state = slot.Runner is null
            ? (effective == FeatureMode.Disabled ? FeatureState.Disabled : FeatureState.Running)
            : slot.State;
        return new FeatureStatus
        {
            Id = id,
            DisplayName = slot.Descriptor.DisplayName,
            ConfiguredMode = _configuration.GetConfigured(id),
            EffectiveMode = effective,
            HasRunner = slot.Runner is not null,
            State = state,
            LastError = slot.LastError,
            ConsecutiveFailures = slot.ConsecutiveFailures,
            NextRetryAt = slot.NextRetryAt,
        };
    }

    private void Signal() => _signals.Writer.TryWrite(true);

    // 事件处理函数只发信号：不等待、不抛出（ADR-0009 §1.2）
    private void OnSafetyChanged(object? sender, SafetyResolution resolution) => SignalSafely();

    private void OnConfigurationChanged(object? sender, FeatureId feature) => SignalSafely();

    private void SignalSafely()
    {
        try
        {
            Signal();
        }
        catch (Exception ex)
        {
            LogSignalFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "FeatureSupervisor started: {FeatureCount} feature(s), {RunnerCount} with a runner")]
    private partial void LogStarted(int featureCount, int runnerCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting feature {Feature}")]
    private partial void LogStarting(string feature);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stopping feature {Feature}")]
    private partial void LogStopping(string feature);

    [LoggerMessage(Level = LogLevel.Information, Message = "Feature {Feature} stopped")]
    private partial void LogStopped(string feature);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Feature {Feature} failed while stopping")]
    private partial void LogStopFaulted(Exception exception, string feature);

    [LoggerMessage(Level = LogLevel.Error, Message = "Feature {Feature} did not stop within {Seconds} seconds; no longer waiting")]
    private partial void LogStopTimedOut(string feature, double seconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "Feature {Feature} failed ({Failures} consecutive failure(s))")]
    private partial void LogRunnerFailed(Exception exception, string feature, int failures);

    [LoggerMessage(Level = LogLevel.Error, Message = "Feature {Feature} returned without being cancelled ({Failures} consecutive failure(s))")]
    private partial void LogRunnerReturned(string feature, int failures);

    [LoggerMessage(Level = LogLevel.Error, Message = "Feature {Feature} failed {Failures} times in a row; it stays stopped until restarted")]
    private partial void LogGaveUp(string feature, int failures);

    [LoggerMessage(Level = LogLevel.Information, Message = "Restart requested for feature {Feature}")]
    private partial void LogRestartRequested(string feature);

    [LoggerMessage(Level = LogLevel.Error, Message = "Evaluating features failed")]
    private partial void LogEvaluationFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Signalling the feature supervisor failed")]
    private partial void LogSignalFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Feature runners did not stop within {Seconds} seconds during shutdown")]
    private partial void LogShutdownTimedOut(double seconds);

    private sealed class Slot(FeatureDescriptor descriptor, IFeature? runner)
    {
        public FeatureDescriptor Descriptor { get; } = descriptor;

        public IFeature? Runner { get; } = runner;

        public FeatureState State { get; set; } = FeatureState.Disabled;

        public string? LastError { get; set; }

        public int ConsecutiveFailures { get; set; }

        public DateTimeOffset? NextRetryAt { get; set; }

        public Task? Run { get; set; }

        public CancellationTokenSource? RunCts { get; set; }

        public CancellationTokenSource? RetryCts { get; set; }

        public bool StopRequested { get; set; }

        public long StartedAt { get; set; }
    }
}
