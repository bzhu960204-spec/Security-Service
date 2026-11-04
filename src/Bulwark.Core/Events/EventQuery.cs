namespace Bulwark.Core.Events;

public sealed record EventQuery
{
    /// <summary>包含该时刻。</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>包含该时刻。</summary>
    public DateTimeOffset? To { get; init; }

    public string? Category { get; init; }

    public EventSeverity? MinSeverity { get; init; }

    /// <summary>键集分页：只返回 id 小于该值的事件，按 id 倒序。</summary>
    public long? BeforeId { get; init; }

    /// <summary>上限 1000，超出按 1000 处理；小于 1 抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public int Limit { get; init; } = 100;
}
