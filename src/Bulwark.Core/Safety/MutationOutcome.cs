namespace Bulwark.Core.Safety;

/// <param name="MutationRecordId">Applied 时对应 mutations 表的 ID（用于撤销）。</param>
public sealed record MutationOutcome(
    MutationDisposition Disposition,
    FeatureMode EffectiveMode,
    long? MutationRecordId,
    string? Error);
