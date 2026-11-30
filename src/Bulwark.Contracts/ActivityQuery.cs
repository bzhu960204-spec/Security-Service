namespace Bulwark.Contracts;

/// <summary>行为日志查询（ADR-0012 §4）：按 id 倒序的键集分页。</summary>
public sealed record ActivityQuery
{
    public const int MaxLimit = 500;
    public const int MaxImageContainsLength = 260;

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }

    /// <summary>不区分大小写的子串匹配；最多 260 字符。</summary>
    public string? ImageContains { get; init; }

    public long? BeforeId { get; init; }

    /// <summary>1–500，超出范围 → InvalidArgument。</summary>
    public int Limit { get; init; } = 100;
}
