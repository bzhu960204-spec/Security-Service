using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class UpdatesRecentCheck : IComplianceCheck
{
    private const int PassMaxAgeDays = 35;
    private const int WarningMaxAgeDays = 60;

    private const string SourceNote = "（依据已安装更新的记录，可能比实际滞后）";

    private const string Recommendation = "打开“设置 → Windows 更新”，点击“检查更新”，安装全部可用的更新，并按提示重启电脑。";

    public string Id => "updates.recent";

    public string Title => "最近安装的系统更新";

    public ComplianceCategory Category => ComplianceCategory.Updates;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Updates.Value is not { } updates)
        {
            return CheckResults.Unavailable(Id, facts.Updates);
        }

        if (updates.LastHotfixInstalledOn is not { } installed)
        {
            return CheckResults.Fail(Id, "没有找到已安装更新的记录" + SourceNote, Recommendation);
        }

        var age = FactAge.Since(facts.CollectedAt, installed);
        var detail = "上次安装系统更新：" + FactAge.Describe(age) + SourceNote;
        if (age <= TimeSpan.FromDays(PassMaxAgeDays))
        {
            return CheckResults.Pass(Id, detail);
        }

        return age <= TimeSpan.FromDays(WarningMaxAgeDays)
            ? CheckResults.Warning(Id, detail, Recommendation)
            : CheckResults.Fail(Id, detail, Recommendation);
    }
}
