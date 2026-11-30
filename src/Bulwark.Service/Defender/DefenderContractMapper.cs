using Bulwark.Contracts;
using Bulwark.Core.Defender;

using ContractScanKind = Bulwark.Contracts.DefenderScanKind;
using CoreScanKind = Bulwark.Core.Defender.DefenderScanKind;

namespace Bulwark.Service.Defender;

/// <summary>Core Defender 模型与 Contracts DTO 的映射（ADR-0001：二者分开定义）。</summary>
internal static class DefenderContractMapper
{
    public static DefenderStatusInfo ToContract(DefenderStatus status, DefenderOperationState? scan, DefenderOperationState? update) => new()
    {
        Available = status.Available,
        UnavailableReason = status.UnavailableReason,
        AmRunningMode = status.AmRunningMode,
        AntivirusEnabled = status.AntivirusEnabled,
        RealTimeProtectionEnabled = status.RealTimeProtectionEnabled,
        BehaviorMonitorEnabled = status.BehaviorMonitorEnabled,
        IsTamperProtected = status.IsTamperProtected,
        EngineVersion = status.EngineVersion,
        SignatureVersion = status.SignatureVersion,
        SignatureLastUpdated = status.SignatureLastUpdated,
        QuickScanEndTime = status.QuickScanEndTime,
        FullScanEndTime = status.FullScanEndTime,
        CurrentScan = scan is null ? null : ToContract(scan),
        CurrentUpdate = update is null ? null : ToContract(update),
    };

    public static DefenderOperationInfo ToContract(DefenderOperationState state) => new()
    {
        Operation = state.Operation switch
        {
            DefenderOperation.QuickScan => DefenderOperationKind.QuickScan,
            DefenderOperation.FullScan => DefenderOperationKind.FullScan,
            DefenderOperation.CustomScan => DefenderOperationKind.CustomScan,
            DefenderOperation.SignatureUpdate => DefenderOperationKind.SignatureUpdate,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Operation, "Unknown Defender operation."),
        },
        StartedAt = state.StartedAt,
    };

    public static DefenderThreatInfo ToContract(DefenderThreat threat) => new()
    {
        ThreatId = threat.ThreatId,
        ThreatName = threat.ThreatName,
        SeverityId = threat.SeverityId,
        DetectedAt = threat.DetectedAt,
        ActionTaken = threat.ActionTaken,
        Resources = [.. threat.Resources],
        IsActive = threat.IsActive,
    };

    public static CoreScanKind ToCore(ContractScanKind kind) => kind switch
    {
        ContractScanKind.Quick => CoreScanKind.Quick,
        ContractScanKind.Full => CoreScanKind.Full,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown scan kind."),
    };
}
