using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance;

/// <summary>一条合规检查规则（ADR-0010 §3）。</summary>
public interface IComplianceCheck
{
    /// <summary>小写点分，例如 "defender.realtime"；发布后不可修改。</summary>
    string Id { get; }

    /// <summary>中文，例如“Defender 实时保护”。</summary>
    string Title { get; }

    ComplianceCategory Category { get; }

    ComplianceSeverity Severity { get; }

    /// <summary>纯函数。依赖的事实不可用 → Unknown，Detail 为不可用原因。不得抛出异常。</summary>
    ComplianceCheckResult Evaluate(ComplianceFacts facts);
}
