namespace Bulwark.Core.Events;

/// <summary>某一时刻之后的事件数量，按类别和严重级别分组。</summary>
public sealed record EventCounts(long Total, IReadOnlyDictionary<string, long> ByCategory, IReadOnlyDictionary<EventSeverity, long> BySeverity);
