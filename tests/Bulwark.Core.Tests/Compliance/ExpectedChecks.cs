using Bulwark.Core.Compliance;

namespace Bulwark.Core.Tests.Compliance;

/// <summary>ADR-0010 §4 检查清单的期望表（独立于实现手写，用来核对元数据）。</summary>
internal static class ExpectedChecks
{
    public sealed record Expectation(
        string Id,
        string Title,
        ComplianceCategory Category,
        ComplianceSeverity Severity,
        string? RemediationId,
        FactGroup[] RequiredGroups);

    public static IReadOnlyList<Expectation> All { get; } =
    [
        new("defender.active", "Defender 防病毒处于活动状态", ComplianceCategory.Antivirus, ComplianceSeverity.High, null, [FactGroup.Defender]),
        new("defender.realtime", "实时保护", ComplianceCategory.Antivirus, ComplianceSeverity.High, null, [FactGroup.Defender]),
        new("defender.signatures", "病毒库新鲜度", ComplianceCategory.Antivirus, ComplianceSeverity.High, null, [FactGroup.Defender]),
        new("defender.tamper", "防篡改保护", ComplianceCategory.Antivirus, ComplianceSeverity.Medium, null, [FactGroup.Defender]),
        new("defender.pua", "阻止潜在不需要的应用", ComplianceCategory.Antivirus, ComplianceSeverity.Medium, "defender.enable-pua", [FactGroup.Defender]),
        new("defender.cloud", "云保护", ComplianceCategory.Antivirus, ComplianceSeverity.Low, null, [FactGroup.Defender]),
        new("defender.quick-scan", "最近的快速扫描", ComplianceCategory.Antivirus, ComplianceSeverity.Low, null, [FactGroup.Defender]),
        new("firewall.profiles", "防火墙（域 / 专用 / 公用）", ComplianceCategory.Firewall, ComplianceSeverity.High, "firewall.enable-profiles", [FactGroup.Firewall]),
        new("encryption.system-drive", "系统盘加密", ComplianceCategory.Encryption, ComplianceSeverity.High, null, [FactGroup.Encryption]),
        new("updates.recent", "最近安装的系统更新", ComplianceCategory.Updates, ComplianceSeverity.High, null, [FactGroup.Updates]),
        new("updates.service", "Windows 更新服务未被禁用", ComplianceCategory.Updates, ComplianceSeverity.Medium, "updates.enable-service", [FactGroup.Updates]),
        new("accounts.daily-standard", "日常账号不是管理员", ComplianceCategory.Accounts, ComplianceSeverity.High, null, [FactGroup.Accounts]),
        new("accounts.builtin-admin", "内置 Administrator 已禁用", ComplianceCategory.Accounts, ComplianceSeverity.Medium, null, [FactGroup.Accounts]),
        new("accounts.guest", "来宾账户已禁用", ComplianceCategory.Accounts, ComplianceSeverity.Medium, null, [FactGroup.Accounts]),
        new("boot.secure-boot", "安全启动", ComplianceCategory.BootSecurity, ComplianceSeverity.Medium, null, [FactGroup.SecureBoot]),
        new("hardening.uac", "用户账户控制（UAC）", ComplianceCategory.Hardening, ComplianceSeverity.High, "hardening.uac-default", [FactGroup.Hardening]),
        new("hardening.smartscreen", "SmartScreen", ComplianceCategory.Hardening, ComplianceSeverity.Medium, null, [FactGroup.Hardening]),
        new("hardening.autorun", "禁止所有驱动器自动运行", ComplianceCategory.Hardening, ComplianceSeverity.Low, "hardening.disable-autorun", [FactGroup.Hardening]),
        new("hardening.smb1", "SMBv1 已关闭", ComplianceCategory.Hardening, ComplianceSeverity.Medium, null, [FactGroup.Hardening]),
        new("hardening.remote-desktop", "远程桌面已关闭", ComplianceCategory.Hardening, ComplianceSeverity.Low, null, [FactGroup.Hardening]),
    ];

    public static Expectation For(string id) => All.Single(e => e.Id == id);
}
