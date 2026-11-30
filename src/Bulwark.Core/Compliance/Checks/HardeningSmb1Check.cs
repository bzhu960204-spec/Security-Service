using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class HardeningSmb1Check : IComplianceCheck
{
    public string Id => "hardening.smb1";

    public string Title => "SMBv1 已关闭";

    public ComplianceCategory Category => ComplianceCategory.Hardening;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Hardening.Value is not { } hardening)
        {
            return CheckResults.Unavailable(Id, facts.Hardening);
        }

        return hardening.Smb1ServerEnabled switch
        {
            false => CheckResults.Pass(Id, "SMBv1 已关闭"),
            true => CheckResults.Fail(
                Id,
                "过时且不安全的 SMBv1 文件共享协议已开启",
                "在开始菜单中搜索“启用或关闭 Windows 功能”，取消勾选“SMB 1.0/CIFS 文件共享支持”，点击“确定”，按提示重启电脑。"),
            null => CheckResults.Unknown(Id, "无法确定 SMBv1 是否开启"),
        };
    }
}
