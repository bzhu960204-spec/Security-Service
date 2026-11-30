using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderTamperCheck : IComplianceCheck
{
    public string Id => "defender.tamper";

    public string Title => "防篡改保护";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        return defender.IsTamperProtected switch
        {
            true => CheckResults.Pass(Id, "防篡改保护已开启"),
            false => CheckResults.Fail(
                Id,
                "防篡改保护已关闭",
                "打开“Windows 安全中心 → 病毒和威胁防护 → 管理设置”，开启“防篡改保护”。"),
            null => CheckResults.Unknown(Id, "当前版本的 Defender 不提供防篡改保护的状态"),
        };
    }
}
