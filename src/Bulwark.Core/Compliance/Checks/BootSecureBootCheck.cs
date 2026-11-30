using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class BootSecureBootCheck : IComplianceCheck
{
    public string Id => "boot.secure-boot";

    public string Title => "安全启动";

    public ComplianceCategory Category => ComplianceCategory.BootSecurity;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.SecureBoot.Value is not { } secureBoot)
        {
            return CheckResults.Unavailable(Id, facts.SecureBoot);
        }

        return secureBoot.UefiSecureBootEnabled switch
        {
            true => CheckResults.Pass(Id, "安全启动已开启"),
            false => CheckResults.Fail(
                Id,
                "安全启动未开启",
                "需要在固件设置中开启：重启电脑，在开机画面出现时按电脑厂商指定的按键（常见为 F2、F10、F12 或 Del）进入 BIOS/UEFI 设置，在“Boot”或“Security”页面中把“Secure Boot”设为“Enabled”，保存后重启。不同品牌的菜单名称不同，请参考电脑厂商的说明。"),
            null => CheckResults.Warning(
                Id,
                "传统 BIOS 启动，不支持安全启动",
                "这台电脑以传统 BIOS 方式启动，无法使用安全启动。如果硬件支持 UEFI，可以请专业人员协助转换为 UEFI 启动后再开启安全启动；否则可以忽略此项。"),
        };
    }
}
