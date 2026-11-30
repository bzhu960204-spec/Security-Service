using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderPuaCheck : IComplianceCheck
{
    private const int Disabled = 0;
    private const int Enabled = 1;
    private const int AuditMode = 2;
    private const string RemediationId = "defender.enable-pua";

    private const string Recommendation =
        "打开“Windows 安全中心 → 应用和浏览器控制 → 基于声誉的保护设置”，开启“潜在不需要的应用的阻止”，并勾选“阻止应用”和“阻止下载”；也可以使用一键修复。";

    public string Id => "defender.pua";

    public string Title => "阻止潜在不需要的应用";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!DefenderPrecondition.TryGetActive(facts, Id, out var defender, out var precondition))
        {
            return precondition;
        }

        return defender.PuaProtection switch
        {
            Enabled => CheckResults.Pass(Id, "已阻止潜在不需要的应用"),
            AuditMode => CheckResults.Warning(Id, "潜在不需要的应用只被记录，没有被阻止", Recommendation, RemediationId),
            Disabled => CheckResults.Fail(Id, "没有开启潜在不需要的应用的阻止", Recommendation, RemediationId),
            null => CheckResults.Unknown(Id, "无法读取该设置"),
            _ => CheckResults.Unknown(Id, "无法识别该设置的值"),
        };
    }
}
