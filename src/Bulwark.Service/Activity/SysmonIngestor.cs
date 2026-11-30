using System.Globalization;
using System.Text.Json;

using Bulwark.Core.Activity;
using Bulwark.Core.Events;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Activity;

/// <summary>
/// activity.sysmon 的后台运行体（ADR-0012 §2）：Sysmon 运行且为微软签名时，每 5 秒按记录号续读事件 1、3 并写入数据库；
/// 一批满 1,000 条时立即继续。Sysmon 不在运行（含不受信任）时每 60 秒重新检测，不读取，不算故障。
/// 只读：不执行 Sysmon，不改动系统；不在诊断日志中记录命令行（ADR-0007 §5）。
/// </summary>
internal sealed partial class SysmonIngestor(
    ISysmonDetector detector,
    ISysmonEventReader reader,
    IActivityStore store,
    IEventPublisher events,
    TimeProvider timeProvider,
    ILogger<SysmonIngestor> logger) : IFeature
{
    internal const int BatchSize = 1000;
    internal static readonly TimeSpan DetectInterval = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(5);

    private SysmonState? _lastState;

    public FeatureId Id => ActivityFeatures.Sysmon.Id;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var status = await detector.DetectAsync(cancellationToken).ConfigureAwait(false);
            if (status.State != _lastState)
            {
                LogSysmonState(status.State);
                _lastState = status.State;
            }

            if (status.State != SysmonState.Running)
            {
                await Task.Delay(DetectInterval, timeProvider, cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                await IngestUntilRedetectAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (SysmonLogUnavailableException ex)
            {
                LogLogUnavailable(ex);
                _lastState = null;
                await Task.Delay(DetectInterval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // 读取到需要重新检测为止（每 60 秒检测一次，Sysmon 被停止或替换时及时停止读取）
    private async Task IngestUntilRedetectAsync(CancellationToken cancellationToken)
    {
        var last = await store.GetLastRecordIdAsync(cancellationToken).ConfigureAwait(false);
        if (last is null)
        {
            // 首次运行：只记录最新记录号，不回补历史
            var latest = await reader.ReadAsync(null, BatchSize, cancellationToken).ConfigureAwait(false);
            await store.AppendAsync([], [], latest.LastRecordId, cancellationToken).ConfigureAwait(false);
            last = latest.LastRecordId;
        }

        var startedAt = timeProvider.GetTimestamp();
        while (timeProvider.GetElapsedTime(startedAt) < DetectInterval)
        {
            var batch = await reader.ReadAsync(last.Value, BatchSize, cancellationToken).ConfigureAwait(false);
            if (batch.GapDetected)
            {
                // 续读位置倒退说明日志被清空或重建（ADR-0012 §2）；重置后位置等于最新记录号，不会重复报告
                var reset = batch.LastRecordId < last.Value;
                PublishGap(batch.GapFrom, batch.GapTo, reset);
            }

            var count = batch.Processes.Count + batch.Connections.Count;
            if (count > 0 || batch.LastRecordId != last.Value)
            {
                await store.AppendAsync(batch.Processes, batch.Connections, batch.LastRecordId, cancellationToken).ConfigureAwait(false);
                last = batch.LastRecordId;
            }

            if (count < BatchSize)
            {
                await Task.Delay(ReadInterval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void PublishGap(long? from, long? to, bool reset)
    {
        if (reset)
        {
            LogReset(from, to);
        }
        else
        {
            LogGap(from, to);
        }

        var range = string.Create(CultureInfo.InvariantCulture, $"{from}–{to}");
        var published = events.TryPublish(new SecurityEvent
        {
            OccurredAt = timeProvider.GetUtcNow(),
            Category = EventCategories.Activity,
            Kind = EventKinds.ActivityIngestGap,
            Severity = EventSeverity.Warning,
            Feature = Id,
            Outcome = EventOutcome.Observed,
            Summary = reset
                ? "行为日志有缺口：Sysmon 事件日志已被清空或重置，此前的记录无法再读取；行为日志从当前最新记录继续。"
                : $"行为日志有缺口：Sysmon 事件日志中记录号 {range} 的事件在读取之前已被覆盖。可以加大 Sysmon 事件日志的容量。",
            DataJson = JsonSerializer.Serialize(new { fromRecordId = from, toRecordId = to }),
            CorrelationId = ShortId.New(),
        });
        if (!published)
        {
            LogGapEventDropped();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sysmon state is {State}")]
    private partial void LogSysmonState(SysmonState state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Sysmon event log is unavailable; detecting again later")]
    private partial void LogLogUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sysmon records {From} to {To} were overwritten before they could be read")]
    private partial void LogGap(long? from, long? to);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Sysmon event log was cleared or reset; resuming from record {To} instead of {From}")]
    private partial void LogReset(long? from, long? to);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The activity ingest gap event was dropped because the event queue is full")]
    private partial void LogGapEventDropped();
}
