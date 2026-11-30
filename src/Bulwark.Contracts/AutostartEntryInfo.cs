namespace Bulwark.Contracts;

public sealed record AutostartEntryInfo
{
    public required string Key { get; init; }

    public required AutostartKindValue Kind { get; init; }

    public required AutostartScopeValue Scope { get; init; }

    /// <summary>由 SID 解析（解析失败时为 SID）；Machine 范围为 null。</summary>
    public string? UserName { get; init; }

    public required string Location { get; init; }

    public required string Name { get; init; }

    public required string Command { get; init; }

    public string? ImagePath { get; init; }

    public required bool Enabled { get; init; }

    /// <summary>ImagePath 为 null 时为 Unknown。</summary>
    public required SignatureStatusValue SignatureStatus { get; init; }

    public string? Publisher { get; init; }

    public required bool IsMicrosoft { get; init; }

    public string? Detail { get; init; }
}
