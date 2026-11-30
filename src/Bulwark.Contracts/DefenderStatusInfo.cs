namespace Bulwark.Contracts;

public sealed record DefenderStatusInfo
{
    /// <summary>Defender 的 WMI 接口不可用时为 false，其余状态字段为默认值。</summary>
    public required bool Available { get; init; }

    /// <summary>不可用时的中文原因。</summary>
    public string? UnavailableReason { get; init; }

    /// <summary>例如 Normal、Passive、EDR Block Mode。</summary>
    public string? AmRunningMode { get; init; }

    public required bool AntivirusEnabled { get; init; }

    public required bool RealTimeProtectionEnabled { get; init; }

    public required bool BehaviorMonitorEnabled { get; init; }

    public bool? IsTamperProtected { get; init; }

    public string? EngineVersion { get; init; }

    public string? SignatureVersion { get; init; }

    public DateTimeOffset? SignatureLastUpdated { get; init; }

    public DateTimeOffset? QuickScanEndTime { get; init; }

    public DateTimeOffset? FullScanEndTime { get; init; }

    /// <summary>壁垒发起的、正在进行的扫描。</summary>
    public DefenderOperationInfo? CurrentScan { get; init; }

    /// <summary>壁垒发起的、正在进行的病毒库更新。</summary>
    public DefenderOperationInfo? CurrentUpdate { get; init; }
}
