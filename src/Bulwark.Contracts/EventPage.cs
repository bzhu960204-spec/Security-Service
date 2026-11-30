namespace Bulwark.Contracts;

public sealed record EventPage
{
    public required IReadOnlyList<SecurityEventInfo> Items { get; init; }

    /// <summary>还有更多时为最后一项的 Id。</summary>
    public long? NextBeforeId { get; init; }
}
