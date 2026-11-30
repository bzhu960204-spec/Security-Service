namespace Bulwark.Contracts;

/// <summary>一次开机的耗时。</summary>
public sealed record BootRecordInfo
{
    public required DateTimeOffset BootStartedAt { get; init; }

    public required long BootTimeMs { get; init; }

    public required long MainPathBootTimeMs { get; init; }

    public required long PostBootTimeMs { get; init; }

    /// <summary>按拖慢时间倒序。</summary>
    public required IReadOnlyList<BootDegradationInfo> Degradations { get; init; }
}
