namespace Bulwark.Core.Events;

public interface IEventStore
{
    Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken);

    /// <summary>from（含）之后的事件数量，按类别和严重级别分组。</summary>
    Task<EventCounts> CountAsync(DateTimeOffset from, CancellationToken cancellationToken);

    /// <summary>
    /// 删除 olderThan 之前、且类别不在 keepCategories 中的事件；再删除超出 maxRows 的最旧事件（同样跳过 keepCategories）。
    /// 分批进行。返回删除的行数。
    /// </summary>
    Task<long> PruneAsync(DateTimeOffset olderThan, long maxRows, IReadOnlyCollection<string> keepCategories, CancellationToken cancellationToken);

    /// <summary>删除 olderThan 之前、类别为 category 的事件（用于 audit 的单独保留期）。</summary>
    Task<long> PruneCategoryAsync(string category, DateTimeOffset olderThan, CancellationToken cancellationToken);
}
