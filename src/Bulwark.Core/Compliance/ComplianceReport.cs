namespace Bulwark.Core.Compliance;

public sealed record ComplianceReport
{
    public required DateTimeOffset CollectedAt { get; init; }

    /// <summary>只会是 Pass / Warning / Fail。</summary>
    public required ComplianceStatus Overall { get; init; }

    public required IReadOnlyList<ComplianceCheckReport> Checks { get; init; }
}
