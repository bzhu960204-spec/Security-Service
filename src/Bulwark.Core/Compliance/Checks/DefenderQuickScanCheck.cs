using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderQuickScanCheck : IComplianceCheck
{
    private const int PassMaxAgeDays = 7;
    private const int WarningMaxAgeDays = 30;

    private const string Recommendation = "打开“Windows 安全中心 → 病毒和威胁防护”，点击“快速扫描”。";

    public string Id => "defender.quick-scan";

    public string Title => "最近的快速扫描";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.Low;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        if (defender.QuickScanEndTime is not { } scanned)
        {
            return CheckResults.Warning(Id, "没有快速扫描的记录", Recommendation);
        }

        var age = FactAge.Since(facts.CollectedAt, scanned);
        var detail = "上次快速扫描：" + FactAge.Describe(age);
        if (age <= TimeSpan.FromDays(PassMaxAgeDays))
        {
            return CheckResults.Pass(Id, detail);
        }

        // ADR-0010 §4：超过 30 天也只是 Warning（Low 级），只在说明中强调
        return age <= TimeSpan.FromDays(WarningMaxAgeDays)
            ? CheckResults.Warning(Id, detail, Recommendation)
            : CheckResults.Warning(Id, detail + "，已超过 30 天", Recommendation);
    }
}
