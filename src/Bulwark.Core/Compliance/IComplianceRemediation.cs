using Bulwark.Core.Compliance.Facts;
using Bulwark.Core.Safety;

namespace Bulwark.Core.Compliance;

/// <summary>一键修复（ADR-0010 §5，实现在 T1.6）。</summary>
public interface IComplianceRemediation
{
    /// <summary>与 <see cref="ComplianceCheckResult.RemediationId"/> 对应。</summary>
    string Id { get; }

    /// <summary>修复的是哪一项检查。</summary>
    string CheckId { get; }

    /// <summary>中文，例如“开启全部防火墙配置文件”。</summary>
    string Title { get; }

    /// <summary>
    /// 根据当前快照构造改动；当前快照中该检查已经不是 Fail / Warning 时返回 null（无需修复）。
    /// 返回的改动 Feature = compliance.remediate，Kind = Remediate。
    /// </summary>
    ISystemMutation? CreateMutation(ComplianceFacts facts);
}
