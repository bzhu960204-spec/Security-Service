namespace Bulwark.Core.Compliance;

public sealed record ComplianceCheckResult
{
    public required string CheckId { get; init; }

    public required ComplianceStatus Status { get; init; }

    /// <summary>中文：现在的状态，例如“实时保护已关闭”。</summary>
    public required string Detail { get; init; }

    /// <summary>中文：怎么做才能达标（不达标时必填）。</summary>
    public string? Recommendation { get; init; }

    /// <summary>有一键修复且结果为 Fail / Warning 时填写（ADR-0010 §5）。</summary>
    public string? RemediationId { get; init; }
}
