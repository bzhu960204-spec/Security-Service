namespace Bulwark.Contracts;

public sealed record AutostartListInfo
{
    public required DateTimeOffset CollectedAt { get; init; }

    public required IReadOnlyList<AutostartEntryInfo> Entries { get; init; }

    public required IReadOnlyList<AutostartSourceErrorInfo> Errors { get; init; }
}
