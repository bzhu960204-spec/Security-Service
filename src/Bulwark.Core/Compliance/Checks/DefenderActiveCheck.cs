using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class DefenderActiveCheck : IComplianceCheck
{
    private const string PassiveMode = "Passive Mode";
    private const string SxsPassiveMode = "SxS Passive Mode";

    public string Id => "defender.active";

    public string Title => "Defender 防病毒处于活动状态";

    public ComplianceCategory Category => ComplianceCategory.Antivirus;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Defender.Value is not { } defender)
        {
            return CheckResults.Unavailable(Id, facts.Defender);
        }

        var mode = defender.AmRunningMode;
        if (string.Equals(mode, DefenderPrecondition.NormalMode, StringComparison.Ordinal) && defender.AntivirusEnabled)
        {
            return CheckResults.Pass(Id, "Microsoft Defender 防病毒正在作为主防护运行");
        }

        if (string.Equals(mode, PassiveMode, StringComparison.Ordinal) || string.Equals(mode, SxsPassiveMode, StringComparison.Ordinal))
        {
            return CheckResults.Warning(
                Id,
                "另一款杀毒软件正在作为主防护运行",
                "如果你仍在使用那款杀毒软件，请确认它已开启并保持最新；如果已经不再使用，请在“设置 → 应用 → 安装的应用”中将其卸载，Defender 会自动恢复为主防护。");
        }

        return CheckResults.Fail(
            Id,
            "Microsoft Defender 防病毒没有在运行",
            "打开“Windows 安全中心 → 病毒和威胁防护”，按页面提示开启 Microsoft Defender 防病毒；如果选项无法打开，可能是其他杀毒软件残留导致的，请将其彻底卸载后重启电脑。");
    }
}
