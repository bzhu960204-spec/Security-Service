using System.Globalization;

namespace Bulwark.Core.Boot;

/// <summary>把 Diagnostics-Performance 事件分组为每次开机的记录（纯函数，T1.12 §1）。</summary>
public static class BootEventGrouper
{
    /// <summary>
    /// 按时间排序后，每个事件 100 开始一组；之后的 101（应用）、102（驱动）、103（服务）、106–110（其他）归入最近的一组，
    /// 直到下一个 100；第一个 100 之前的事件丢弃。结果按开机时间倒序，每组的降速项按拖慢时间倒序。
    /// </summary>
    public static IReadOnlyList<BootRecord> Group(IEnumerable<RawBootEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        // 同一时刻的 100 排在降速事件之前
        var ordered = events
            .OrderBy(e => e.TimeCreated)
            .ThenBy(e => e.EventId == BootEventIds.BootCompleted ? 0 : 1);

        var groups = new List<(RawBootEvent Boot, List<BootDegradation> Degradations)>();
        foreach (var item in ordered)
        {
            if (item.EventId == BootEventIds.BootCompleted)
            {
                groups.Add((item, []));
                continue;
            }

            if (groups.Count == 0 || KindOf(item.EventId) is not { } kind)
            {
                continue;
            }

            groups[^1].Degradations.Add(new BootDegradation(
                kind,
                GetString(item, BootEventIds.Name) ?? DefaultName(item.EventId),
                GetString(item, BootEventIds.FriendlyName),
                GetInt64(item, BootEventIds.TotalTime),
                GetInt64(item, BootEventIds.DegradationTime)));
        }

        return groups
            .Select(g => new BootRecord(
                GetTime(g.Boot, BootEventIds.BootStartTime) ?? g.Boot.TimeCreated,
                GetInt64(g.Boot, BootEventIds.BootTime),
                GetInt64(g.Boot, BootEventIds.MainPathBootTime),
                GetInt64(g.Boot, BootEventIds.BootPostBootTime),
                [.. g.Degradations.OrderByDescending(d => d.DegradationTimeMs)]))
            .Reverse()
            .ToList();
    }

    internal static BootDegradationKind? KindOf(int eventId) => eventId switch
    {
        BootEventIds.Application => BootDegradationKind.Application,
        BootEventIds.Driver => BootDegradationKind.Driver,
        BootEventIds.Service => BootDegradationKind.Service,
        >= BootEventIds.FirstOther and <= BootEventIds.LastOther => BootDegradationKind.Other,
        _ => null,
    };

    // 部分“其他”类事件没有 Name 字段
    private static string DefaultName(int eventId) => eventId switch
    {
        106 => "后台优化",
        107 => "计算机组策略",
        108 => "用户组策略",
        109 => "设备初始化",
        110 => "会话初始化",
        _ => string.Create(CultureInfo.InvariantCulture, $"事件 {eventId}"),
    };

    private static string? GetString(RawBootEvent item, string field) =>
        item.Fields.TryGetValue(field, out var value) && value?.ToString() is { Length: > 0 } text ? text : null;

    private static long GetInt64(RawBootEvent item, string field)
    {
        if (!item.Fields.TryGetValue(field, out var value))
        {
            return 0;
        }

        return value switch
        {
            long number => number,
            string text => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            IConvertible convertible => ToInt64(convertible),
            _ => 0,
        };
    }

    private static long ToInt64(IConvertible value)
    {
        try
        {
            return value.ToInt64(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return 0;
        }
    }

    private static DateTimeOffset? GetTime(RawBootEvent item, string field) =>
        item.Fields.TryGetValue(field, out var value)
            ? value switch
            {
                DateTimeOffset time => time,
                // 事件数据中的时间是 UTC；未标明时按 UTC 处理
                DateTime { Kind: DateTimeKind.Unspecified } time => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)),
                DateTime time => new DateTimeOffset(time.ToUniversalTime()),
                string text when DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) => parsed,
                _ => null,
            }
            : null;
}
