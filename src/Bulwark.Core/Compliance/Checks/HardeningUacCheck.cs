using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class HardeningUacCheck : IComplianceCheck
{
    /// <summary>不提示直接提升。</summary>
    private const int ElevateWithoutPrompting = 0;

    /// <summary>在安全桌面上提示输入凭据。</summary>
    private const int PromptForCredentialsOnSecureDesktop = 1;

    /// <summary>在安全桌面上提示同意。</summary>
    private const int PromptForConsentOnSecureDesktop = 2;

    /// <summary>对非 Windows 程序提示同意（Windows 默认值）。</summary>
    private const int PromptForConsentForNonWindowsBinaries = 5;

    private const string RemediationId = "hardening.uac-default";

    private const string Recommendation =
        "在开始菜单中搜索“更改用户账户控制设置”，把滑块拖到从上往下第二格（Windows 默认值），点击“确定”；也可以使用一键修复。";

    public string Id => "hardening.uac";

    public string Title => "用户账户控制（UAC）";

    public ComplianceCategory Category => ComplianceCategory.Hardening;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Hardening.Value is not { } hardening)
        {
            return CheckResults.Unavailable(Id, facts.Hardening);
        }

        if (!hardening.UacEnabled)
        {
            return CheckResults.Fail(Id, "用户账户控制已关闭", Recommendation, RemediationId);
        }

        if (hardening.ConsentPromptBehaviorAdmin == ElevateWithoutPrompting)
        {
            return CheckResults.Fail(Id, "程序获取管理员权限时不会弹出确认提示", Recommendation, RemediationId);
        }

        var promptIsDefaultOrStricter = hardening.ConsentPromptBehaviorAdmin
            is PromptForCredentialsOnSecureDesktop
            or PromptForConsentOnSecureDesktop
            or PromptForConsentForNonWindowsBinaries;

        return promptIsDefaultOrStricter && hardening.PromptOnSecureDesktop
            ? CheckResults.Pass(Id, "用户账户控制已开启")
            : CheckResults.Warning(Id, "用户账户控制的提示级别低于 Windows 默认设置", Recommendation, RemediationId);
    }
}
