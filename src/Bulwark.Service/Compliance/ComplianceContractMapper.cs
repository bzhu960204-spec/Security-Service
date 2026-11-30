using Bulwark.Contracts;
using Bulwark.Core.Compliance;

namespace Bulwark.Service.Compliance;

/// <summary>Core 合规模型与 Contracts DTO 的映射（ADR-0001：二者分开定义）。未知值按最保守处理。</summary>
internal static class ComplianceContractMapper
{
    public static ComplianceReportInfo ToContract(ComplianceReport report) => new()
    {
        CollectedAt = report.CollectedAt,
        Overall = ToContract(report.Overall),
        Checks = [.. report.Checks.Select(ToContract)],
    };

    public static ComplianceCheckInfo ToContract(ComplianceCheckReport item) => new()
    {
        Id = item.Check.Id,
        Title = item.Check.Title,
        Category = ToContract(item.Check.Category),
        Severity = ToContract(item.Check.Severity),
        Status = ToContract(item.Result.Status),
        Detail = item.Result.Detail,
        Recommendation = item.Result.Recommendation,
        RemediationId = item.Result.RemediationId,
    };

    /// <summary>
    /// 从保存的报告恢复（服务重启后用于比较状态变化）。标题、类别、严重程度取当前规则的定义；
    /// 已不存在的规则被忽略。
    /// </summary>
    public static ComplianceReport ToCore(ComplianceReportInfo info, IEnumerable<IComplianceCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(info.Checks);
        var byId = checks.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var items = new List<ComplianceCheckReport>();
        foreach (var stored in info.Checks)
        {
            if (stored is not null && byId.TryGetValue(stored.Id, out var check))
            {
                items.Add(new ComplianceCheckReport(check, new ComplianceCheckResult
                {
                    CheckId = check.Id,
                    Status = ToCore(stored.Status),
                    Detail = stored.Detail,
                    Recommendation = stored.Recommendation,
                    RemediationId = stored.RemediationId,
                }));
            }
        }

        return new ComplianceReport
        {
            CollectedAt = info.CollectedAt,
            Overall = ToCore(info.Overall),
            Checks = items,
        };
    }

    public static ComplianceStatusValue ToContract(ComplianceStatus status) => status switch
    {
        ComplianceStatus.Pass => ComplianceStatusValue.Pass,
        ComplianceStatus.Warning => ComplianceStatusValue.Warning,
        ComplianceStatus.Fail => ComplianceStatusValue.Fail,
        ComplianceStatus.NotApplicable => ComplianceStatusValue.NotApplicable,
        // 不能把未知结果显示为达标
        _ => ComplianceStatusValue.Unknown,
    };

    public static ComplianceStatus ToCore(ComplianceStatusValue status) => status switch
    {
        ComplianceStatusValue.Pass => ComplianceStatus.Pass,
        ComplianceStatusValue.Warning => ComplianceStatus.Warning,
        ComplianceStatusValue.Fail => ComplianceStatus.Fail,
        ComplianceStatusValue.NotApplicable => ComplianceStatus.NotApplicable,
        _ => ComplianceStatus.Unknown,
    };

    public static ComplianceCategoryValue ToContract(ComplianceCategory category) => category switch
    {
        ComplianceCategory.Antivirus => ComplianceCategoryValue.Antivirus,
        ComplianceCategory.Firewall => ComplianceCategoryValue.Firewall,
        ComplianceCategory.Encryption => ComplianceCategoryValue.Encryption,
        ComplianceCategory.Updates => ComplianceCategoryValue.Updates,
        ComplianceCategory.Accounts => ComplianceCategoryValue.Accounts,
        ComplianceCategory.BootSecurity => ComplianceCategoryValue.BootSecurity,
        // 未知类别归入最后一组“系统加固”，仍然显示
        _ => ComplianceCategoryValue.Hardening,
    };

    public static ComplianceSeverityValue ToContract(ComplianceSeverity severity) => severity switch
    {
        ComplianceSeverity.Low => ComplianceSeverityValue.Low,
        ComplianceSeverity.Medium => ComplianceSeverityValue.Medium,
        // 未知按最严重显示
        _ => ComplianceSeverityValue.High,
    };
}
