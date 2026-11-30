using System.Diagnostics.Eventing.Reader;
using System.Globalization;

using Bulwark.Core.Activity;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Activity;

/// <summary>
/// 按记录号续读 Sysmon 的事件 1、3（ADR-0012 §2）。字段用 <see cref="EventLogPropertySelector"/> 按名称选取，不解析整段 XML。
/// 只读；日志不存在或无权读取 → <see cref="SysmonLogUnavailableException"/>。不记录任何字段值（命令行属于数据库，ADR-0007 §5）。
/// </summary>
public sealed partial class SysmonEventReader(ILogger<SysmonEventReader> logger) : ISysmonEventReader
{
    internal const int ProcessCreateEventId = 1;
    internal const int NetworkConnectEventId = 3;

    internal const string LatestQuery = "*";

    public Task<SysmonEventBatch> ReadAsync(long? afterRecordId, int maxEvents, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEvents, 1);
        if (afterRecordId is { } after)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(after, nameof(afterRecordId));
        }

        return Task.Run(() => Read(afterRecordId, maxEvents, cancellationToken), cancellationToken);
    }

    internal static string EventsAfterQuery(long afterRecordId) => string.Create(
        CultureInfo.InvariantCulture,
        $"*[System[(EventID={ProcessCreateEventId} or EventID={NetworkConnectEventId}) and EventRecordID > {afterRecordId}]]");

    internal static string AnyAfterQuery(long afterRecordId) => string.Create(
        CultureInfo.InvariantCulture,
        $"*[System[EventRecordID > {afterRecordId}]]");

    /// <summary>
    /// 缺口：记录号大于 N 的第一条记录（不限事件 ID）不是 N + 1，说明中间的记录已被日志轮转覆盖。返回缺失的范围。
    /// </summary>
    internal static (long From, long To)? FindGap(long afterRecordId, long? firstRecordIdAfter) =>
        firstRecordIdAfter is { } first && first > afterRecordId + 1 ? (afterRecordId + 1, first - 1) : null;

    private SysmonEventBatch Read(long? afterRecordId, int maxEvents, CancellationToken cancellationToken)
    {
        try
        {
            if (afterRecordId is not { } after)
            {
                // 首次运行：从当前最新记录开始，不回补历史
                return new SysmonEventBatch([], [], FirstRecordId(LatestQuery, reverse: true) ?? 0, false, null, null);
            }

            return ReadAfter(after, maxEvents, cancellationToken);
        }
        catch (EventLogNotFoundException ex)
        {
            throw new SysmonLogUnavailableException("The Sysmon event log does not exist.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new SysmonLogUnavailableException("The Sysmon event log is not readable.", ex);
        }
    }

    /// <summary>
    /// 日志被清空或重建：续读位置 N 大于日志中最新的记录号（空日志为 0）。返回 (N, 最新记录号)，
    /// 续读位置随后重置为最新记录号，不回补（ADR-0012 §2）。
    /// </summary>
    internal static (long From, long To)? FindReset(long afterRecordId, long newestRecordId) =>
        afterRecordId > newestRecordId ? (afterRecordId, newestRecordId) : null;

    private SysmonEventBatch ReadAfter(long after, int maxEvents, CancellationToken cancellationToken)
    {
        var firstAfter = FirstRecordId(AnyAfterQuery(after), reverse: false);
        if (firstAfter is null)
        {
            // 没有比 N 新的记录：要么没有新事件，要么日志已被清空（记录号重新编号）
            if (FindReset(after, FirstRecordId(LatestQuery, reverse: true) ?? 0) is { } reset)
            {
                // LastRecordId 小于 N 表示重置；GapFrom = 旧的 N，GapTo = 新的最新记录号
                return new SysmonEventBatch([], [], reset.To, true, reset.From, reset.To);
            }

            return new SysmonEventBatch([], [], after, false, null, null);
        }

        var gap = FindGap(after, firstAfter);

        var processes = new List<ProcessActivity>();
        var connections = new List<NetworkActivity>();
        var last = after;
        var skipped = 0;

        using var reader = new EventLogReader(new EventLogQuery(SysmonDetector.LogName, PathType.LogName, EventsAfterQuery(after)));
        using var processSelector = CreateSelector(SysmonFieldParser.ProcessCreateFields);
        using var networkSelector = CreateSelector(SysmonFieldParser.NetworkConnectFields);
        for (var read = 0; read < maxEvents; read++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var record = reader.ReadEvent();
            if (record is null)
            {
                break;
            }

            if (record.RecordId is not { } recordId || record is not EventLogRecord logRecord)
            {
                skipped++;
                continue;
            }

            last = Math.Max(last, recordId);
            switch (record.Id)
            {
                case ProcessCreateEventId when SysmonFieldParser.ParseProcessCreate(recordId, Values(logRecord, processSelector)) is { } process:
                    processes.Add(process);
                    break;
                case NetworkConnectEventId when SysmonFieldParser.ParseNetworkConnect(recordId, Values(logRecord, networkSelector)) is { } connection:
                    connections.Add(connection);
                    break;
                default:
                    skipped++;
                    break;
            }
        }

        if (skipped > 0)
        {
            LogSkipped(skipped);
        }

        if (gap is { } missing)
        {
            // 跳过缺口，避免同一个缺口在下次读取时再次报告
            last = Math.Max(last, missing.To);
            return new SysmonEventBatch(processes, connections, last, true, missing.From, missing.To);
        }

        return new SysmonEventBatch(processes, connections, last, false, null, null);
    }

    private static long? FirstRecordId(string queryText, bool reverse)
    {
        var query = new EventLogQuery(SysmonDetector.LogName, PathType.LogName, queryText) { ReverseDirection = reverse };
        using var reader = new EventLogReader(query);
        using var record = reader.ReadEvent();
        return record?.RecordId;
    }

    private static object?[] Values(EventLogRecord record, EventLogPropertySelector selector) => [.. record.GetPropertyValues(selector)];

    private static EventLogPropertySelector CreateSelector(IReadOnlyList<string> fields) =>
        new(fields.Select(name => $"Event/EventData/Data[@Name='{name}']"));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Count} Sysmon events whose fields could not be parsed")]
    private partial void LogSkipped(int count);
}
