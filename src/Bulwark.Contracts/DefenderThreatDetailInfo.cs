namespace Bulwark.Contracts;

/// <summary>管理员管道上的完整威胁记录，包含受影响的资源（ADR-0009 §6）。</summary>
public sealed record DefenderThreatDetailInfo
{
    public required long ThreatId { get; init; }

    public required string ThreatName { get; init; }

    /// <summary>0 未知、1 低、2 中、3 高、4 严重。</summary>
    public required int SeverityId { get; init; }

    public required DateTimeOffset DetectedAt { get; init; }

    /// <summary>中文，例如“已隔离”。</summary>
    public string? ActionTaken { get; init; }

    /// <summary>受影响的资源（文件路径、URL 等），最多 20 项。</summary>
    public required IReadOnlyList<string> Resources { get; init; }

    public required bool IsActive { get; init; }
}
