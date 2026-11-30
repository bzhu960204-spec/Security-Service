using System.Globalization;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Events;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Defender;

/// <summary>
/// defender.monitor 的后台运行体（ADR-0009 §1.1、§2.2）：每 60 秒读取一次防护状态和威胁记录。
/// 新威胁 → defender.threat_detected（Critical）；防护项由开变为关 → defender.protection_changed（Warning）；
/// 任何变化 → 推送 DefenderChanged。读取失败只记录 Warning，下次继续（不算运行体故障）。只读，不改动系统。
/// </summary>
internal sealed partial class DefenderMonitor(
    IDefenderClient client,
    IEventPublisher events,
    INotificationPublisher notifications,
    TimeProvider timeProvider,
    ILogger<DefenderMonitor> logger) : IFeature
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private DefenderStatus? _lastStatus;
    private IReadOnlyList<DefenderThreat>? _lastThreats;

    // 见过的 ThreatID 和最晚的检测时间：一次读取失败（返回空列表）后不会把已有威胁当作新威胁再报一遍；
    // 同一 ThreatID 再次被检测到（检测时间更晚）仍会报告
    private readonly HashSet<long> _seenThreatIds = [];
    private DateTimeOffset? _latestDetection;
    private bool _threatBaselineEstablished;

    public FeatureId Id => DefenderFeatureIds.Monitor;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            await PollAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>读取一次并与上一次比较。除取消外不抛出。</summary>
    internal async Task PollAsync(CancellationToken cancellationToken)
    {
        DefenderStatus status;
        IReadOnlyList<DefenderThreat> threats;
        try
        {
            status = await client.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            // Defender 不可用时不读取威胁：避免每分钟重复同样的失败
            threats = status.Available ? await client.GetThreatsAsync(cancellationToken).ConfigureAwait(false) : [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReadFailed(ex);
            return;
        }

        var first = _lastStatus is null;
        var correlationId = ShortId.New();
        if (!first)
        {
            PublishProtectionChanges(_lastStatus!, status, correlationId);
        }

        if (status.Available)
        {
            DetectNewThreats(threats, correlationId);
        }

        var changed = !first && (status != _lastStatus || !SameThreats(_lastThreats!, threats));
        _lastStatus = status;
        _lastThreats = threats;
        if (changed)
        {
            notifications.Publish(new ServerNotification { Topic = NotificationTopic.DefenderChanged });
        }
    }

    // 第一次成功读取到威胁列表时只建立基线，不报告已有的威胁
    private void DetectNewThreats(IReadOnlyList<DefenderThreat> threats, string correlationId)
    {
        var latestBefore = _latestDetection;
        if (_threatBaselineEstablished)
        {
            var reported = new HashSet<long>();
            foreach (var threat in threats.OrderBy(t => t.DetectedAt))
            {
                var isNew = !_seenThreatIds.Contains(threat.ThreatId) || (latestBefore is { } latest && threat.DetectedAt > latest);
                if (isNew && reported.Add(threat.ThreatId))
                {
                    PublishThreat(threat, correlationId);
                }
            }
        }

        _threatBaselineEstablished = true;
        foreach (var threat in threats)
        {
            _seenThreatIds.Add(threat.ThreatId);
            if (_latestDetection is null || threat.DetectedAt > _latestDetection)
            {
                _latestDetection = threat.DetectedAt;
            }
        }
    }

    private void PublishThreat(DefenderThreat threat, string correlationId) => Publish(new SecurityEvent
    {
        OccurredAt = timeProvider.GetUtcNow(),
        Category = EventCategories.Defender,
        Kind = EventKinds.DefenderThreatDetected,
        Severity = EventSeverity.Critical,
        Feature = DefenderFeatureIds.Monitor,
        Outcome = EventOutcome.Observed,
        Subject = threat.ThreatName,
        Summary = threat.ActionTaken is { } action
            ? $"Defender 发现威胁：{threat.ThreatName}（{action}）"
            : $"Defender 发现威胁：{threat.ThreatName}",
        DataJson = JsonSerializer.Serialize(new
        {
            threatId = threat.ThreatId,
            severity = threat.SeverityId,
            resources = threat.Resources.Take(DefenderThreat.MaxResources).ToArray(),
        }),
        CorrelationId = correlationId,
    });

    private void PublishProtectionChanges(DefenderStatus before, DefenderStatus after, string correlationId)
    {
        // 只比较两次都读取成功的状态：Defender 暂时不可读不等于防护被关闭
        if (!before.Available || !after.Available)
        {
            return;
        }

        PublishIfTurnedOff("RealTimeProtectionEnabled", "实时保护", before.RealTimeProtectionEnabled, after.RealTimeProtectionEnabled, correlationId);
        PublishIfTurnedOff("AntivirusEnabled", "病毒防护", before.AntivirusEnabled, after.AntivirusEnabled, correlationId);
        PublishIfTurnedOff("IsTamperProtected", "篡改防护", before.IsTamperProtected, after.IsTamperProtected, correlationId);
    }

    private void PublishIfTurnedOff(string field, string name, bool? before, bool? after, string correlationId)
    {
        if (before != true || after != false)
        {
            return;
        }

        Publish(new SecurityEvent
        {
            OccurredAt = timeProvider.GetUtcNow(),
            Category = EventCategories.Defender,
            Kind = EventKinds.DefenderProtectionChanged,
            Severity = EventSeverity.Warning,
            Feature = DefenderFeatureIds.Monitor,
            Outcome = EventOutcome.Observed,
            Subject = name,
            Summary = $"Defender {name}已关闭",
            DataJson = JsonSerializer.Serialize(new
            {
                field,
                before = before.Value.ToString(CultureInfo.InvariantCulture),
                after = after.Value.ToString(CultureInfo.InvariantCulture),
            }),
            CorrelationId = correlationId,
        });
    }

    private void Publish(SecurityEvent securityEvent)
    {
        if (!events.TryPublish(securityEvent))
        {
            LogEventDropped(securityEvent.Kind);
        }
    }

    private static bool SameThreats(IReadOnlyList<DefenderThreat> before, IReadOnlyList<DefenderThreat> after) =>
        before.Count == after.Count
        && before.Zip(after).All(pair =>
            pair.First.ThreatId == pair.Second.ThreatId
            && pair.First.DetectedAt == pair.Second.DetectedAt
            && pair.First.IsActive == pair.Second.IsActive
            && pair.First.ActionTaken == pair.Second.ActionTaken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading Defender status failed; retrying at the next interval")]
    private partial void LogReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A {Kind} event was dropped because the event queue is full")]
    private partial void LogEventDropped(string kind);
}
