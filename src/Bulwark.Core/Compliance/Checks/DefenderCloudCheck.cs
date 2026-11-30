using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderCloudCheck : IComplianceCheck
{
    private const int Disabled = 0;

    public string Id => "defender.cloud";

    public string Title => "云保护";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.Low;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        return defender.MapsReporting switch
        {
            null => CheckResults.Unknown(Id, "无法读取该设置"),
            Disabled => CheckResults.Warning(
                Id,
                "云保护已关闭",
                "打开“Windows 安全中心 → 病毒和威胁防护 → 管理设置”，开启“云提供的保护”。"),
            _ => CheckResults.Pass(Id, "云保护已开启"),
        };
    }
}
