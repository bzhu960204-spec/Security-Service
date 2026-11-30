namespace Bulwark.Contracts;

/// <summary>
/// 用户管道上的威胁记录：只有威胁本身的信息，不含文件路径、URL、用户等资源信息（ADR-0009 §6）。
/// 完整记录（含资源）见 <see cref="DefenderThreatDetailInfo"/>，只能经管理员管道读取。
/// </summary>
public sealed record DefenderThreatInfo
{
    public required long ThreatId { get; init; }

    public required string ThreatName { get; init; }

    /// <summary>0 未知、1 低、2 中、3 高、4 严重。</summary>
    public required int SeverityId { get; init; }

    public required DateTimeOffset DetectedAt { get; init; }

    /// <summary>中文，例如“已隔离”。</summary>
    public string? ActionTaken { get; init; }

    public required bool IsActive { get; init; }
}
