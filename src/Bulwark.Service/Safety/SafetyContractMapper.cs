using Bulwark.Core.Safety;

using ContractCeiling = Bulwark.Contracts.SafetyCeiling;

namespace Bulwark.Service.Safety;

/// <summary>Core 模型到 Contracts DTO 的映射（ADR-0001：二者分开定义）。</summary>
internal static class SafetyContractMapper
{
    public static Contracts.SafetyStatus ToContract(SafetyResolution resolution, bool panicInProgress, bool degraded) => new()
    {
        Ceiling = ToContract(resolution.Ceiling),
        Sources = [.. resolution.Sources.Select(s => new Contracts.SafetySource
        {
            Name = s.Name,
            Ceiling = s.Ceiling is { } value ? ToContract(value) : null,
            Detail = s.Detail,
        })],
        PanicInProgress = panicInProgress,
        DegradedMode = degraded,
    };

    public static Contracts.PanicResult ToContract(PanicOutcome outcome) => new()
    {
        RevertedCount = outcome.RevertedCount,
        FailedCount = outcome.FailedCount,
        Items = [.. outcome.Items.Select(i => new Contracts.PanicItemResult
        {
            Description = i.Description,
            Succeeded = i.Succeeded,
            Error = i.Error,
        })],
    };

    public static ContractCeiling ToContract(SafetyCeiling ceiling) => ceiling switch
    {
        SafetyCeiling.Off => ContractCeiling.Off,
        SafetyCeiling.ObserveOnly => ContractCeiling.ObserveOnly,
        SafetyCeiling.Full => ContractCeiling.Full,
        // 未知值按最严格处理
        _ => ContractCeiling.Off,
    };
}
