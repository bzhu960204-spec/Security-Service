namespace Bulwark.Contracts;

public sealed record EventQueryRequest
{
    public const int MaxLimit = 500;

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }

    /// <summary>必须是服务端定义的事件类别。</summary>
    public string? Category { get; init; }

    public EventSeverityLevel? MinSeverity { get; init; }

    public long? BeforeId { get; init; }

    /// <summary>1–500，超出范围 → InvalidArgument。</summary>
    public int Limit { get; init; } = 100;
}
