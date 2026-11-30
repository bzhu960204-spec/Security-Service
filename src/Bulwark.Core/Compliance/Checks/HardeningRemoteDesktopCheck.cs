using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class HardeningRemoteDesktopCheck : IComplianceCheck
{
    public string Id => "hardening.remote-desktop";

    public string Title => "远程桌面已关闭";

    public ComplianceCategory Category => ComplianceCategory.Hardening;

    public ComplianceSeverity Severity => ComplianceSeverity.Low;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Hardening.Value is not { } hardening)
        {
            return CheckResults.Unavailable(Id, facts.Hardening);
        }

        return hardening.RemoteDesktopEnabled
            ? CheckResults.Warning(
                Id,
                "远程桌面已开启。如不需要远程连接，建议关闭",
                "打开“设置 → 系统 → 远程桌面”，关闭“远程桌面”。")
            : CheckResults.Pass(Id, "远程桌面已关闭");
    }
}
