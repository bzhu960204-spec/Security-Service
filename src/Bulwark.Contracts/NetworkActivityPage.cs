namespace Bulwark.Contracts;

public sealed record NetworkActivityPage
{
    public required IReadOnlyList<NetworkActivityInfo> Items { get; init; }

    /// <summary>还有更多时为最后一项的 Id。</summary>
    public long? NextBeforeId { get; init; }
}
