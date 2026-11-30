using Bulwark.Core.Features;

using ContractFeatureMode = Bulwark.Contracts.FeatureMode;
using ContractFeatureState = Bulwark.Contracts.FeatureState;
using CoreFeatureMode = Bulwark.Core.Safety.FeatureMode;
using CoreFeatureState = Bulwark.Core.Features.FeatureState;

namespace Bulwark.Service.Features;

/// <summary>Core 模型与 Contracts DTO 的映射（ADR-0001：二者分开定义）。未知值按最保守处理。</summary>
internal static class FeatureContractMapper
{
    public static Contracts.FeatureInfo ToContract(FeatureStatus status, FeatureDescriptor descriptor) => new()
    {
        Id = status.Id.Value,
        DisplayName = status.DisplayName,
        Description = descriptor.Description,
        ConfiguredMode = ToContract(status.ConfiguredMode),
        EffectiveMode = ToContract(status.EffectiveMode),
        HasRunner = status.HasRunner,
        State = ToContract(status.State),
        LastError = status.LastError,
        ConsecutiveFailures = status.ConsecutiveFailures,
        NextRetryAt = status.NextRetryAt,
    };

    public static ContractFeatureMode ToContract(CoreFeatureMode mode) => mode switch
    {
        CoreFeatureMode.Disabled => ContractFeatureMode.Disabled,
        CoreFeatureMode.Audit => ContractFeatureMode.Audit,
        CoreFeatureMode.Learn => ContractFeatureMode.Learn,
        CoreFeatureMode.Enforce => ContractFeatureMode.Enforce,
        // 未知值按最严格处理：显示为已禁用，不让界面以为功能在拦截
        _ => ContractFeatureMode.Disabled,
    };

    /// <summary>调用方必须先用 Enum.IsDefined 校验；未知值按最保守的 Disabled 处理，绝不映射为 Enforce。</summary>
    public static CoreFeatureMode ToCore(ContractFeatureMode mode) => mode switch
    {
        ContractFeatureMode.Disabled => CoreFeatureMode.Disabled,
        ContractFeatureMode.Audit => CoreFeatureMode.Audit,
        ContractFeatureMode.Learn => CoreFeatureMode.Learn,
        ContractFeatureMode.Enforce => CoreFeatureMode.Enforce,
        _ => CoreFeatureMode.Disabled,
    };

    public static ContractFeatureState ToContract(CoreFeatureState state) => state switch
    {
        CoreFeatureState.Disabled => ContractFeatureState.Disabled,
        CoreFeatureState.Running => ContractFeatureState.Running,
        CoreFeatureState.Faulted => ContractFeatureState.Faulted,
        CoreFeatureState.Stopping => ContractFeatureState.Stopping,
        // 未知状态不能显示为“运行中”
        _ => ContractFeatureState.Faulted,
    };
}
