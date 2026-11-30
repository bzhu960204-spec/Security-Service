namespace Bulwark.Contracts;

public sealed record EventStatsRequest
{
    public const int MaxDaysBack = 90;

    /// <summary>不早于 90 天前。</summary>
    public required DateTimeOffset From { get; init; }
}
