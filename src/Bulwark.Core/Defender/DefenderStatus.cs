namespace Bulwark.Core.Defender;

public sealed record DefenderStatus
{
    /// <summary>WMI 命名空间不可用（例如未安装、被第三方杀软替代后不可读）→ false，其余字段为默认值。</summary>
    public required bool Available { get; init; }

    /// <summary>不可用时的中文原因。</summary>
    public string? UnavailableReason { get; init; }

    public string? AmRunningMode { get; init; }

    public required bool AntivirusEnabled { get; init; }

    public required bool RealTimeProtectionEnabled { get; init; }

    public required bool BehaviorMonitorEnabled { get; init; }

    public bool? IsTamperProtected { get; init; }

    /// <summary>AMEngineVersion。</summary>
    public string? EngineVersion { get; init; }

    /// <summary>AntivirusSignatureVersion。</summary>
    public string? SignatureVersion { get; init; }

    public DateTimeOffset? SignatureLastUpdated { get; init; }

    public DateTimeOffset? QuickScanEndTime { get; init; }

    public DateTimeOffset? FullScanEndTime { get; init; }

    public static DefenderStatus Unavailable(string reason) => new()
    {
        Available = false,
        UnavailableReason = reason,
        AntivirusEnabled = false,
        RealTimeProtectionEnabled = false,
        BehaviorMonitorEnabled = false,
    };
}
