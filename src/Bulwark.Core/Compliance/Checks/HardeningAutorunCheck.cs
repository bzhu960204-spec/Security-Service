using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class HardeningAutorunCheck : IComplianceCheck
{
    private const string RemediationId = "hardening.disable-autorun";

    public string Id => "hardening.autorun";

    public string Title => "禁止所有驱动器自动运行";

    public ComplianceCategory Category => ComplianceCategory.Hardening;

    public ComplianceSeverity Severity => ComplianceSeverity.Low;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Hardening.Value is not { } hardening)
        {
            return CheckResults.Unavailable(Id, facts.Hardening);
        }

        return hardening.AutoRunDisabledForAllDrives
            ? CheckResults.Pass(Id, "所有驱动器都已禁止自动运行")
            : CheckResults.Warning(
                Id,
                "没有禁止所有驱动器自动运行，插入 U 盘、光盘时可能自动运行其中的程序",
                "使用一键修复，禁止所有驱动器自动运行；也可以打开“设置 → 蓝牙和其他设备 → 自动播放”，关闭“在所有媒体和设备上使用自动播放”。",
                RemediationId);
    }
}
