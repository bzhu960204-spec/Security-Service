namespace Bulwark.Contracts;

public sealed record MutationQueryRequest
{
    public const int MaxLimit = 200;

    public long? BeforeId { get; init; }

    /// <summary>1–200，超出范围 → InvalidArgument。</summary>
    public int Limit { get; init; } = 50;
}
