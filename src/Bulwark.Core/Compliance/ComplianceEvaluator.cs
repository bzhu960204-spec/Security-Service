using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance;

public static class ComplianceEvaluator
{
    internal const string EvaluationErrorDetail = "检查时发生错误";

    /// <summary>
    /// 依次执行每条规则；规则抛出异常（违反接口约定）→ 该项为 Unknown，Detail “检查时发生错误”，不影响其他项。
    /// Overall 按 ADR-0010 §3 计算。结果按 Category、再按 Severity（高到低）、再按 Id 排序。
    /// </summary>
    public static ComplianceReport Evaluate(IEnumerable<IComplianceCheck> checks, ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(facts);

        var reports = checks
            .Select(check => new ComplianceCheckReport(check, EvaluateOne(check, facts)))
            .OrderBy(r => r.Check.Category)
            .ThenByDescending(r => r.Check.Severity)
            .ThenBy(r => r.Check.Id, StringComparer.Ordinal)
            .ToArray();

        return new ComplianceReport
        {
            CollectedAt = facts.CollectedAt,
            Overall = ComputeOverall(reports),
            Checks = reports,
        };
    }

    /// <summary>比较两次报告，返回状态发生变化的 (checkId, before, after)；before 中没有的项不算变化。</summary>
    public static IReadOnlyList<ComplianceStatusChange> Compare(ComplianceReport before, ComplianceReport after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var previous = new Dictionary<string, ComplianceStatus>(StringComparer.Ordinal);
        foreach (var report in before.Checks)
        {
            previous[report.Result.CheckId] = report.Result.Status;
        }

        var changes = new List<ComplianceStatusChange>();
        foreach (var report in after.Checks)
        {
            if (previous.TryGetValue(report.Result.CheckId, out var old) && old != report.Result.Status)
            {
                changes.Add(new ComplianceStatusChange(report.Result.CheckId, old, report.Result.Status));
            }
        }

        return changes;
    }

    private static ComplianceCheckResult EvaluateOne(IComplianceCheck check, ComplianceFacts facts)
    {
        try
        {
            return check.Evaluate(facts);
        }
        // 规则约定不得抛出异常；违反约定的规则只影响自己这一项（T1.4 任务卡）。日志由调用方（功能宿主）根据 Unknown 结果记录
        catch (Exception)
        {
            return new ComplianceCheckResult
            {
                CheckId = check.Id,
                Status = ComplianceStatus.Unknown,
                Detail = EvaluationErrorDetail,
            };
        }
    }

    private static ComplianceStatus ComputeOverall(IReadOnlyCollection<ComplianceCheckReport> reports)
    {
        if (reports.Any(r => r.Result.Status == ComplianceStatus.Fail && r.Check.Severity == ComplianceSeverity.High))
        {
            return ComplianceStatus.Fail;
        }

        if (reports.Any(r => r.Result.Status is ComplianceStatus.Fail or ComplianceStatus.Warning))
        {
            return ComplianceStatus.Warning;
        }

        return ComplianceStatus.Pass;
    }
}
