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

    /// <summary>不包含撤销载荷、错误详情、ActorSid（用户管道不暴露）。</summary>
    public static Contracts.MutationInfo ToContract(MutationRecord record) => new()
    {
        Id = record.Id,
        Feature = record.Feature.Value,
        Kind = ToContract(record.Kind),
        Subject = record.Subject,
        Description = record.Description,
        Status = ToContract(record.Status),
        Revertible = record.Undo is not null && record.Status is (MutationStatus.Applied or MutationStatus.Unknown),
        CreatedAt = record.CreatedAt,
        AppliedAt = record.AppliedAt,
        RevertedAt = record.RevertedAt,
    };

    public static Contracts.MutationStatusValue ToContract(MutationStatus status) => status switch
    {
        MutationStatus.Pending => Contracts.MutationStatusValue.Pending,
        MutationStatus.Applied => Contracts.MutationStatusValue.Applied,
        MutationStatus.Failed => Contracts.MutationStatusValue.Failed,
        MutationStatus.Unknown => Contracts.MutationStatusValue.Unknown,
        MutationStatus.Reverted => Contracts.MutationStatusValue.Reverted,
        MutationStatus.RevertFailed => Contracts.MutationStatusValue.RevertFailed,
        // 无法确定是否已改动
        _ => Contracts.MutationStatusValue.Unknown,
    };

    public static Contracts.MutationKindValue ToContract(MutationKind kind) => kind switch
    {
        MutationKind.Intercept => Contracts.MutationKindValue.Intercept,
        MutationKind.Remediate => Contracts.MutationKindValue.Remediate,
        MutationKind.Operate => Contracts.MutationKindValue.Operate,
        // 按影响最大的拦截类显示
        _ => Contracts.MutationKindValue.Intercept,
    };

    public static Contracts.MutationDispositionValue ToContract(MutationDisposition disposition) => disposition switch
    {
        MutationDisposition.Applied => Contracts.MutationDispositionValue.Applied,
        MutationDisposition.Simulated => Contracts.MutationDispositionValue.Simulated,
        MutationDisposition.Skipped => Contracts.MutationDispositionValue.Skipped,
        MutationDisposition.Failed => Contracts.MutationDispositionValue.Failed,
        // 不能把未知结果当作成功
        _ => Contracts.MutationDispositionValue.Failed,
    };
}
