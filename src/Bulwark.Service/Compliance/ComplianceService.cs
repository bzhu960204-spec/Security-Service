using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Compliance;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Settings;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Compliance;

/// <summary>
/// 合规服务（T1.20、ADR-0010 §1）：采集事实 → 评估规则 → 与上一次比较并发布变化事件 → 保存 → 推送 ComplianceChanged。
/// 同一时间只运行一次；启动时读回上次保存的报告。
/// </summary>
internal sealed partial class ComplianceService : IComplianceRunner, IHostedService, IDisposable
{
    internal const string ReportSettingKey = "compliance.last_report";

    internal static readonly TimeSpan OnDemandInterval = TimeSpan.FromSeconds(30);

    private readonly IComplianceFactSource _source;
    private readonly IReadOnlyList<IComplianceCheck> _checks;
    private readonly IEventPublisher _events;
    private readonly INotificationPublisher _notifications;
    private readonly ISettingsStore _settings;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _time;
    private readonly ILogger<ComplianceService> _logger;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _sync = new();
    private Task<ComplianceReport>? _running;
    private ComplianceReport? _latest;
    private long? _lastOnDemand;

    public ComplianceService(
        IComplianceFactSource source,
        IEnumerable<IComplianceCheck> checks,
        IEventPublisher events,
        INotificationPublisher notifications,
        ISettingsStore settings,
        ICorrelationContext correlation,
        TimeProvider timeProvider,
        ILogger<ComplianceService> logger)
    {
        _source = source;
        _checks = [.. checks];
        _events = events;
        _notifications = notifications;
        _settings = settings;
        _correlation = correlation;
        _time = timeProvider;
        _logger = logger;
    }

    public ComplianceReport? Latest
    {
        get
        {
            lock (_sync)
            {
                return _latest;
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken) => await _stopping.CancelAsync().ConfigureAwait(false);

    public void Dispose() => _stopping.Dispose();

    /// <summary>运行中再次调用 → 等待并返回同一次运行的结果。调用方取消只是不再等待。</summary>
    public Task<ComplianceReport> RunAsync(string trigger, CancellationToken cancellationToken)
    {
        Task<ComplianceReport> run;
        lock (_sync)
        {
            // Task.Run：运行体不在锁内同步执行
            run = _running ??= Task.Run(() => RunCoreAsync(trigger), CancellationToken.None);
        }

        return run.WaitAsync(cancellationToken);
    }

    /// <summary>按需运行的频率限制：距上次按需运行不足 30 秒 → false。</summary>
    public bool TryBeginOnDemand()
    {
        lock (_sync)
        {
            if (_lastOnDemand is { } last && _time.GetElapsedTime(last) < OnDemandInterval)
            {
                return false;
            }

            _lastOnDemand = _time.GetTimestamp();
            return true;
        }
    }

    // 读回失败（包括内容损坏）→ 视为没有报告
    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await _settings.GetAsync<ComplianceReportInfo>(ReportSettingKey, cancellationToken).ConfigureAwait(false) is not { } stored)
            {
                return;
            }

            var report = ComplianceContractMapper.ToCore(stored, _checks);
            lock (_sync)
            {
                _latest ??= report;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogLoadFailed(ex);
        }
    }

    private async Task<ComplianceReport> RunCoreAsync(string trigger)
    {
        try
        {
            var started = _time.GetTimestamp();
            var facts = await _source.CollectAsync(_stopping.Token).ConfigureAwait(false);
            var report = ComplianceEvaluator.Evaluate(_checks, facts);

            ComplianceReport? previous;
            lock (_sync)
            {
                previous = _latest;
                _latest = report;
            }

            if (previous is not null)
            {
                PublishChanges(previous, report, trigger);
            }

            await SaveAsync(report).ConfigureAwait(false);
            _notifications.Publish(new ServerNotification { Topic = NotificationTopic.ComplianceChanged });
            var elapsedMs = (long)_time.GetElapsedTime(started).TotalMilliseconds;
            LogCompleted(trigger, report.Overall, elapsedMs);
            return report;
        }
        finally
        {
            lock (_sync)
            {
                _running = null;
            }
        }
    }

    private void PublishChanges(ComplianceReport previous, ComplianceReport current, string trigger)
    {
        var changes = ComplianceEvaluator.Compare(previous, current);
        if (changes.Count == 0)
        {
            return;
        }

        // 后台运行没有 RPC 关联 ID：每次运行生成一个（ADR-0009 §3）
        var correlationId = _correlation.CurrentCorrelationId ?? ShortId.New();
        var titles = current.Checks.ToDictionary(c => c.Check.Id, c => c.Check.Title, StringComparer.Ordinal);
        foreach (var change in changes)
        {
            var title = titles.GetValueOrDefault(change.CheckId, change.CheckId);
            var published = _events.TryPublish(new SecurityEvent
            {
                OccurredAt = current.CollectedAt,
                Category = EventCategories.Compliance,
                Kind = EventKinds.ComplianceStatusChanged,
                Severity = change is { Before: ComplianceStatus.Pass, After: ComplianceStatus.Fail } ? EventSeverity.Warning : EventSeverity.Info,
                Feature = ComplianceFeatures.Check.Id,
                Outcome = EventOutcome.Observed,
                Subject = change.CheckId,
                Summary = $"合规项“{title}”由{Describe(change.Before)}变为{Describe(change.After)}",
                DataJson = JsonSerializer.Serialize(new
                {
                    checkId = change.CheckId,
                    before = change.Before.ToString(),
                    after = change.After.ToString(),
                    trigger,
                }),
                CorrelationId = correlationId,
            });
            if (!published)
            {
                LogEventDropped(change.CheckId);
            }
        }
    }

    private async Task SaveAsync(ComplianceReport report)
    {
        try
        {
            await _settings.SetAsync(ReportSettingKey, ComplianceContractMapper.ToContract(report), null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 保存失败只影响重启后的首屏；内存中的报告照常可用
            LogSaveFailed(ex);
        }
    }

    internal static string Describe(ComplianceStatus status) => status switch
    {
        ComplianceStatus.Pass => "达标",
        ComplianceStatus.Warning => "需注意",
        ComplianceStatus.Fail => "不达标",
        ComplianceStatus.NotApplicable => "不适用",
        _ => "无法确定",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Compliance check ({Trigger}) completed: {Overall} in {ElapsedMs} ms")]
    private partial void LogCompleted(string trigger, ComplianceStatus overall, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved compliance report could not be read; starting without one")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Saving the compliance report failed")]
    private partial void LogSaveFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Compliance status change for {CheckId} was dropped because the event queue is full")]
    private partial void LogEventDropped(string checkId);
}
