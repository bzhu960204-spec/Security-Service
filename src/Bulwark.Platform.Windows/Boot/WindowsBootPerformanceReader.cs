using System.Diagnostics.Eventing.Reader;

using Bulwark.Core.Boot;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Boot;

/// <summary>
/// 从 Microsoft-Windows-Diagnostics-Performance/Operational 读取开机耗时（T1.12 §2）。只读；
/// 读取该日志需要管理员或 SYSTEM，否则抛 <see cref="BootPerformanceUnavailableException"/>。
/// </summary>
public sealed partial class WindowsBootPerformanceReader(ILogger<WindowsBootPerformanceReader> logger) : IBootPerformanceReader
{
    public const string LogName = "Microsoft-Windows-Diagnostics-Performance/Operational";

    internal const string Query = "*[System[(EventID>=100 and EventID<=110)]]";

    internal const string AccessDeniedReason = "需要管理员权限才能读取开机性能诊断日志。";
    internal const string NotFoundReason = "此系统上没有开机性能诊断日志。";
    internal const string ReadFailedReason = "读取开机性能诊断日志时出错。";

    // 耗时上限（ADR-0009 §1.1）：最多读取这么多条事件
    internal const int MaxEventsToRead = 5000;

    public Task<IReadOnlyList<BootRecord>> ReadAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return Task.Run(() => Read(count, cancellationToken), cancellationToken);
    }

    private IReadOnlyList<BootRecord> Read(int count, CancellationToken cancellationToken)
    {
        try
        {
            var events = ReadRawEvents(count, cancellationToken);
            return [.. BootEventGrouper.Group(events).Take(count)];
        }
        catch (UnauthorizedAccessException ex)
        {
            LogUnavailable(ex);
            throw new BootPerformanceUnavailableException(AccessDeniedReason, ex);
        }
        catch (EventLogNotFoundException ex)
        {
            LogUnavailable(ex);
            throw new BootPerformanceUnavailableException(NotFoundReason, ex);
        }
        catch (EventLogException ex)
        {
            LogUnavailable(ex);
            throw new BootPerformanceUnavailableException(ReadFailedReason, ex);
        }
    }

    private static List<RawBootEvent> ReadRawEvents(int count, CancellationToken cancellationToken)
    {
        var query = new EventLogQuery(LogName, PathType.LogName, Query) { ReverseDirection = true };
        using var reader = new EventLogReader(query);
        using var selector = new EventLogPropertySelector(
            BootEventIds.FieldNames.Select(name => $"Event/EventData/Data[@Name='{name}']"));

        // 倒序读取：一次开机的降速事件记录在它的事件 100 之后，因此倒序时先于它出现；读到第 count 个 100 即可停止
        var result = new List<RawBootEvent>();
        var boots = 0;
        while (boots < count && result.Count < MaxEventsToRead)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var record = reader.ReadEvent();
            if (record is null)
            {
                break;
            }

            if (ToRaw(record, selector) is not { } raw)
            {
                continue;
            }

            result.Add(raw);
            if (raw.EventId == BootEventIds.BootCompleted)
            {
                boots++;
            }
        }

        return result;
    }

    private static RawBootEvent? ToRaw(EventRecord record, EventLogPropertySelector selector)
    {
        if (record.TimeCreated is not { } created || record is not EventLogRecord logRecord)
        {
            return null;
        }

        var values = logRecord.GetPropertyValues(selector);
        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
        for (var i = 0; i < BootEventIds.FieldNames.Count && i < values.Count; i++)
        {
            if (ToFieldValue(values[i]) is { } value)
            {
                fields[BootEventIds.FieldNames[i]] = value;
            }
        }

        return new RawBootEvent(record.Id, ToUtc(created), fields);
    }

    internal static object? ToFieldValue(object? value) => value switch
    {
        null => null,
        DateTime time => ToUtc(time),
        string { Length: 0 } => null,
        _ => value,
    };

    // EventRecord.TimeCreated 是本地时间；事件数据中的 SystemTime 未标明时区时是 UTC
    internal static DateTimeOffset ToUtc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Unspecified => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)),
        _ => new DateTimeOffset(time.ToUniversalTime(), TimeSpan.Zero),
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "The boot performance log is not readable")]
    private partial void LogUnavailable(Exception exception);
}
