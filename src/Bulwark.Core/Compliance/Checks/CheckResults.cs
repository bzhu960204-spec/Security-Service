using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

/// <summary>构造检查结果的公共写法，保证 Recommendation / RemediationId 只在不达标时出现。</summary>
internal static class CheckResults
{
    public static ComplianceCheckResult Pass(string checkId, string detail) => new()
    {
        CheckId = checkId,
        Status = ComplianceStatus.Pass,
        Detail = detail,
    };

    public static ComplianceCheckResult Warning(string checkId, string detail, string recommendation, string? remediationId = null) => new()
    {
        CheckId = checkId,
        Status = ComplianceStatus.Warning,
        Detail = detail,
        Recommendation = recommendation,
        RemediationId = remediationId,
    };

    public static ComplianceCheckResult Fail(string checkId, string detail, string recommendation, string? remediationId = null) => new()
    {
        CheckId = checkId,
        Status = ComplianceStatus.Fail,
        Detail = detail,
        Recommendation = recommendation,
        RemediationId = remediationId,
    };

    public static ComplianceCheckResult NotApplicable(string checkId, string detail) => new()
    {
        CheckId = checkId,
        Status = ComplianceStatus.NotApplicable,
        Detail = detail,
    };

    public static ComplianceCheckResult Unknown(string checkId, string detail) => new()
    {
        CheckId = checkId,
        Status = ComplianceStatus.Unknown,
        Detail = detail,
    };

    public static ComplianceCheckResult Unavailable<T>(string checkId, Fact<T> fact)
        where T : class => Unknown(checkId, fact.UnavailableReason ?? "无法获取所需信息");
}
