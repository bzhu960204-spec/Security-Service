using System.Text.Json;

using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;

using Microsoft.Extensions.Logging;

namespace Bulwark.Core.Defender;

/// <summary>
/// 在后台运行 Defender 扫描与病毒库更新（T1.2）。同一时间最多一个扫描、一个更新；
/// 后台任务使用服务停止令牌，不受发起请求的 RPC 调用取消影响；任务中的任何异常都被捕获（ADR-0006 §4）。
/// 开始和结束各发布一条 defender.scan_started / defender.scan_completed 事件（ADR-0009 §2.2）。
/// </summary>
public sealed partial class DefenderOperationRunner : IDefenderOperationRunner
{
    internal const string SignatureUpdateSubject = "更新病毒库";

    private readonly IDefenderClient _client;
    private readonly IEventPublisher _events;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _time;
    private readonly ILogger<DefenderOperationRunner> _logger;
    private readonly CancellationToken _stopping;
    private readonly Lock _sync = new();
    private DefenderOperationState? _scan;
    private DefenderOperationState? _update;
    private Task _scanTask = Task.CompletedTask;
    private Task _updateTask = Task.CompletedTask;

    /// <param name="stoppingToken">服务停止令牌：服务停止时不再等待 Defender。</param>
    public DefenderOperationRunner(
        IDefenderClient client,
        IEventPublisher events,
        ICorrelationContext correlation,
        TimeProvider timeProvider,
        ILogger<DefenderOperationRunner> logger,
        CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(correlation);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _client = client;
        _events = events;
        _correlation = correlation;
        _time = timeProvider;
        _logger = logger;
        _stopping = stoppingToken;
    }

    /// <summary>操作开始和结束时触发。Core 不能引用 Contracts，由 Service 订阅并推送 DefenderChanged。</summary>
    public event EventHandler? StateChanged;

    public DefenderOperationState? CurrentScan
    {
        get
        {
            lock (_sync)
            {
                return _scan;
            }
        }
    }

    public DefenderOperationState? CurrentUpdate
    {
        get
        {
            lock (_sync)
            {
                return _update;
            }
        }
    }

    public void Start(DefenderOperation operation, string? customPath, string trigger)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown Defender operation.");
        }

        if ((operation == DefenderOperation.CustomScan) != (customPath is not null))
        {
            throw new ArgumentException("A custom path is required for, and only allowed with, a custom scan.", nameof(customPath));
        }

        ArgumentException.ThrowIfNullOrEmpty(trigger);

        var isUpdate = operation == DefenderOperation.SignatureUpdate;
        var state = new DefenderOperationState(operation, _time.GetUtcNow(), trigger);
        // 由 RPC 调用发起时沿用该调用的关联 ID；否则为本次操作生成一个（ADR-0009 §3）
        var correlationId = _correlation.CurrentCorrelationId ?? Guid.NewGuid().ToString("N")[..12];
        lock (_sync)
        {
            if (isUpdate ? _update is not null : _scan is not null)
            {
                throw new InvalidOperationException(isUpdate ? "A signature update is already running." : "A scan is already running.");
            }

            if (isUpdate)
            {
                _update = state;
            }
            else
            {
                _scan = state;
            }

            Publish(state, customPath, correlationId, completed: false, succeeded: true);

            // Task.Run：调用方（闸门）立即返回，不在调用线程上同步执行任何 Defender 调用
            var task = Task.Run(() => RunAsync(state, customPath, correlationId), CancellationToken.None);
            if (isUpdate)
            {
                _updateTask = task;
            }
            else
            {
                _scanTask = task;
            }
        }

        LogStarted(operation, trigger);
        RaiseStateChanged();
    }

    /// <summary>测试用：等待当前所有后台任务结束。</summary>
    internal Task WhenIdleAsync()
    {
        lock (_sync)
        {
            return Task.WhenAll(_scanTask, _updateTask);
        }
    }

    private async Task RunAsync(DefenderOperationState state, string? customPath, string correlationId)
    {
        var succeeded = false;
        try
        {
            switch (state.Operation)
            {
                case DefenderOperation.SignatureUpdate:
                    await _client.RunSignatureUpdateAsync(_stopping).ConfigureAwait(false);
                    break;
                case DefenderOperation.QuickScan:
                    await _client.RunScanAsync(DefenderScanKind.Quick, null, _stopping).ConfigureAwait(false);
                    break;
                case DefenderOperation.FullScan:
                    await _client.RunScanAsync(DefenderScanKind.Full, null, _stopping).ConfigureAwait(false);
                    break;
                default:
                    await _client.RunScanAsync(DefenderScanKind.Custom, customPath, _stopping).ConfigureAwait(false);
                    break;
            }

            succeeded = true;
            LogCompleted(state.Operation);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            LogAbandonedOnStop(state.Operation);
        }
        catch (Exception ex)
        {
            LogFailed(ex, state.Operation);
        }

        try
        {
            lock (_sync)
            {
                if (state.Operation == DefenderOperation.SignatureUpdate)
                {
                    _update = null;
                }
                else
                {
                    _scan = null;
                }
            }

            Publish(state, customPath, correlationId, completed: true, succeeded);
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            // 后台任务不能留下未观察的异常（ADR-0006 §4）
            LogFinishFailed(ex, state.Operation);
        }
    }

    private void Publish(DefenderOperationState state, string? customPath, string correlationId, bool completed, bool succeeded)
    {
        // 主题与摘要对用户管道可见，不含路径；自定义扫描的路径只写入 DataJson（用户管道不返回 DataJson）
        var subject = Subject(state.Operation);
        var published = _events.TryPublish(new SecurityEvent
        {
            OccurredAt = _time.GetUtcNow(),
            Category = EventCategories.Defender,
            Kind = completed ? EventKinds.DefenderScanCompleted : EventKinds.DefenderScanStarted,
            Severity = EventSeverity.Info,
            Feature = DefenderFeatureIds.Actions,
            Outcome = succeeded ? EventOutcome.Allowed : EventOutcome.Failed,
            Subject = subject,
            Summary = Summary(state.Operation, completed, succeeded),
            DataJson = JsonSerializer.Serialize(new { scanType = state.Operation.ToString(), trigger = state.Trigger, path = customPath }),
            CorrelationId = correlationId,
        });
        if (!published)
        {
            LogEventDropped(state.Operation);
        }
    }

    private void RaiseStateChanged()
    {
        if (StateChanged is not { } handlers)
        {
            return;
        }

        // 逐个调用：一个订阅者失败不影响其他订阅者，也不影响操作本身
        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler>())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                LogStateChangedHandlerFailed(ex);
            }
        }
    }

    internal static string Subject(DefenderOperation operation) => operation switch
    {
        DefenderOperation.QuickScan => "快速扫描",
        DefenderOperation.FullScan => "全盘扫描",
        DefenderOperation.CustomScan => "自定义扫描",
        _ => SignatureUpdateSubject,
    };

    private static string Summary(DefenderOperation operation, bool completed, bool succeeded)
    {
        if (operation == DefenderOperation.SignatureUpdate)
        {
            return !completed ? "开始更新 Defender 病毒库" : succeeded ? "Defender 病毒库更新完成" : "病毒库更新未完成";
        }

        var name = operation switch
        {
            DefenderOperation.QuickScan => "快速扫描",
            DefenderOperation.FullScan => "全盘扫描",
            _ => "自定义扫描",
        };
        return !completed ? $"开始 Defender {name}" : succeeded ? $"Defender {name}完成" : "扫描未完成";
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Defender operation {Operation} started (trigger {Trigger})")]
    private partial void LogStarted(DefenderOperation operation, string trigger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Defender operation {Operation} completed")]
    private partial void LogCompleted(DefenderOperation operation);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stopped waiting for Defender operation {Operation} because the service is stopping")]
    private partial void LogAbandonedOnStop(DefenderOperation operation);

    [LoggerMessage(Level = LogLevel.Error, Message = "Defender operation {Operation} failed")]
    private partial void LogFailed(Exception exception, DefenderOperation operation);

    [LoggerMessage(Level = LogLevel.Error, Message = "Finishing Defender operation {Operation} failed")]
    private partial void LogFinishFailed(Exception exception, DefenderOperation operation);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An event for Defender operation {Operation} was dropped because the event queue is full")]
    private partial void LogEventDropped(DefenderOperation operation);

    [LoggerMessage(Level = LogLevel.Error, Message = "A Defender state change handler failed")]
    private partial void LogStateChangedHandlerFailed(Exception exception);
}
