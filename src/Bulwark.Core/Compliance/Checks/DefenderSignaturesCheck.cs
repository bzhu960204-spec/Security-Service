using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderSignaturesCheck : IComplianceCheck
{
    private const int PassMaxAgeDays = 3;
    private const int WarningMaxAgeDays = 7;

    private const string Recommendation =
        "打开“Windows 安全中心 → 病毒和威胁防护 → 病毒和威胁防护更新”，点击“检查更新”；也可以在壁垒的合规页面点击“更新病毒库”。";

    public string Id => "defender.signatures";

    public string Title => "病毒库新鲜度";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        if (defender.SignatureLastUpdated is not { } updated)
        {
            return CheckResults.Fail(Id, "没有找到病毒库的更新记录", Recommendation);
        }

        var age = FactAge.Since(facts.CollectedAt, updated);
        var detail = "病毒库上次更新：" + FactAge.Describe(age);
        if (age <= TimeSpan.FromDays(PassMaxAgeDays))
        {
            return CheckResults.Pass(Id, detail);
        }

        return age <= TimeSpan.FromDays(WarningMaxAgeDays)
            ? CheckResults.Warning(Id, detail, Recommendation)
            : CheckResults.Fail(Id, detail, Recommendation);
    }
}
