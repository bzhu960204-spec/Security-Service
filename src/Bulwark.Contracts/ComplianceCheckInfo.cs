namespace Bulwark.Contracts;

public sealed record ComplianceCheckInfo
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required ComplianceCategoryValue Category { get; init; }

    public required ComplianceSeverityValue Severity { get; init; }

    public required ComplianceStatusValue Status { get; init; }

    /// <summary>中文：现在的状态。</summary>
    public required string Detail { get; init; }

    /// <summary>中文：怎么做才能达标（不达标时有值）。</summary>
    public string? Recommendation { get; init; }

    /// <summary>有一键修复且不达标时有值（ADR-0010 §5）。</summary>
    public string? RemediationId { get; init; }
}
