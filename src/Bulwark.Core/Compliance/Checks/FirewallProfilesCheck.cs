using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class FirewallProfilesCheck : IComplianceCheck
{
    private const string RemediationId = "firewall.enable-profiles";

    private static readonly (string Name, string DisplayName)[] RequiredProfiles =
    [
        ("Domain", "域网络"),
        ("Private", "专用网络"),
        ("Public", "公用网络"),
    ];

    public string Id => "firewall.profiles";

    public string Title => "防火墙（域 / 专用 / 公用）";

    public ComplianceCategory Category => ComplianceCategory.Firewall;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Firewall.Value is not { } firewall)
        {
            return CheckResults.Unavailable(Id, facts.Firewall);
        }

        var disabled = new List<string>();
        var missing = false;
        foreach (var (name, displayName) in RequiredProfiles)
        {
            var profile = firewall.Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (profile is null)
            {
                missing = true;
            }
            else if (!profile.Enabled)
            {
                disabled.Add(displayName);
            }
        }

        if (disabled.Count > 0)
        {
            return CheckResults.Fail(
                Id,
                "以下网络的防火墙已关闭：" + string.Join("、", disabled),
                "打开“Windows 安全中心 → 防火墙和网络保护”，逐个点击显示为关闭的网络，开启“Microsoft Defender 防火墙”；也可以使用一键修复。",
                RemediationId);
        }

        return missing
            ? CheckResults.Unknown(Id, "未能读取全部防火墙配置")
            : CheckResults.Pass(Id, "域网络、专用网络、公用网络的防火墙都已开启");
    }
}
