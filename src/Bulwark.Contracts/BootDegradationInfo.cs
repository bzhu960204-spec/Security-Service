namespace Bulwark.Contracts;

/// <summary>拖慢开机的一项。</summary>
public sealed record BootDegradationInfo
{
    public required BootDegradationKindValue Kind { get; init; }

    /// <summary>文件名或服务名。</summary>
    public required string Name { get; init; }

    public string? FriendlyName { get; init; }

    public required long TotalTimeMs { get; init; }

    public required long DegradationTimeMs { get; init; }
}
