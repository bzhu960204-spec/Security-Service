using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class UpdatesServiceCheck : IComplianceCheck
{
    private const string DisabledStartType = "Disabled";
    private const string RemediationId = "updates.enable-service";

    public string Id => "updates.service";

    public string Title => "Windows 更新服务未被禁用";

    public ComplianceCategory Category => ComplianceCategory.Updates;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Updates.Value is not { } updates)
        {
            return CheckResults.Unavailable(Id, facts.Updates);
        }

        return string.Equals(updates.UpdateServiceStartType, DisabledStartType, StringComparison.OrdinalIgnoreCase)
            ? CheckResults.Fail(
                Id,
                "Windows 更新服务已被禁用，电脑无法获取安全更新",
                "使用一键修复，把“Windows 更新”服务恢复为 Windows 默认的“手动”启动；也可以在开始菜单中搜索“服务”，双击“Windows Update”，把“启动类型”改为“手动”。",
                RemediationId)
            : CheckResults.Pass(Id, "Windows 更新服务未被禁用");
    }
}
