using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderRealtimeCheck : IComplianceCheck
{
    public string Id => "defender.realtime";

    public string Title => "实时保护";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        return defender.RealTimeProtectionEnabled
            ? CheckResults.Pass(Id, "实时保护已开启")
            : CheckResults.Fail(
                Id,
                "实时保护已关闭",
                "打开“Windows 安全中心 → 病毒和威胁防护 → 管理设置”，开启“实时保护”。");
    }
}
