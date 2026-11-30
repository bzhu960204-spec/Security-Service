namespace Bulwark.Contracts;

public sealed record MutationPage
{
    public required IReadOnlyList<MutationInfo> Items { get; init; }

    /// <summary>还有更多时为最后一项的 Id。</summary>
    public long? NextBeforeId { get; init; }
}
