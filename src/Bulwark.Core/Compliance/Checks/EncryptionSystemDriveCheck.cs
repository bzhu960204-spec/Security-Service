using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class EncryptionSystemDriveCheck : IComplianceCheck
{
    public string Id => "encryption.system-drive";

    public string Title => "系统盘加密";

    public ComplianceCategory Category => ComplianceCategory.Encryption;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Encryption.Value is not { } encryption)
        {
            return CheckResults.Unavailable(Id, facts.Encryption);
        }

        switch (encryption.SystemDriveProtection)
        {
            case EncryptionProtection.On:
                return CheckResults.Pass(Id, "系统盘已加密");
            case EncryptionProtection.Off:
                break;
            default:
                return CheckResults.Unknown(Id, "无法确定系统盘的加密状态");
        }

        // 未加密时，家庭版与其他版本的结论不同，必须知道版本
        if (facts.Os.Value is not { } os)
        {
            return CheckResults.Unavailable(Id, facts.Os);
        }

        return os.IsHomeEdition
            ? CheckResults.Warning(
                Id,
                "系统盘未加密。家庭版可在设置中开启设备加密，需要硬件支持",
                "打开“设置 → 隐私和安全性 → 设备加密”（Windows 10 为“设置 → 更新和安全 → 设备加密”）并开启。开启前请先登录 Microsoft 账户，恢复密钥会自动保存在账户中；找不到该选项说明这台电脑的硬件不支持。")
            : CheckResults.Fail(
                Id,
                "系统盘未加密",
                "在开始菜单中搜索“管理 BitLocker”，在系统盘旁点击“启用 BitLocker”，按向导操作，并务必把恢复密钥保存到安全的地方（例如 Microsoft 账户或打印出来）。");
    }
}
