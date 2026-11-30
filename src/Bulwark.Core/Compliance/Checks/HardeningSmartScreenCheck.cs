using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class HardeningSmartScreenCheck : IComplianceCheck
{
    public string Id => "hardening.smartscreen";

    public string Title => "SmartScreen";

    public ComplianceCategory Category => ComplianceCategory.Hardening;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Hardening.Value is not { } hardening)
        {
            return CheckResults.Unavailable(Id, facts.Hardening);
        }

        // null 表示没有任何配置，Windows 默认开启
        return hardening.SmartScreenEnabled is false
            ? CheckResults.Fail(
                Id,
                "SmartScreen 已关闭，运行来历不明的程序时不会再提醒",
                "打开“Windows 安全中心 → 应用和浏览器控制 → 基于声誉的保护设置”，开启“检查应用和文件”。")
            : CheckResults.Pass(Id, "SmartScreen 已开启");
    }
}
