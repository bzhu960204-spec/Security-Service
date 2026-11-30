namespace Bulwark.Contracts;

public sealed record ProcessActivityPage
{
    public required IReadOnlyList<ProcessActivityInfo> Items { get; init; }

    /// <summary>还有更多时为最后一项的 Id。</summary>
    public long? NextBeforeId { get; init; }
}
