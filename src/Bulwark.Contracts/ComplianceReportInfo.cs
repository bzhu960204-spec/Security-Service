namespace Bulwark.Contracts;

public sealed record ComplianceReportInfo
{
    public required DateTimeOffset CollectedAt { get; init; }

    /// <summary>只会是 Pass / Warning / Fail。</summary>
    public required ComplianceStatusValue Overall { get; init; }

    public required IReadOnlyList<ComplianceCheckInfo> Checks { get; init; }
}
