using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Tests.Compliance;

/// <summary>返回固定状态或抛出异常的检查规则，用于测试 <see cref="ComplianceEvaluator"/>。</summary>
internal sealed class StubComplianceCheck(
    string id,
    ComplianceStatus status,
    ComplianceSeverity severity = ComplianceSeverity.Medium,
    ComplianceCategory category = ComplianceCategory.Hardening,
    bool throws = false) : IComplianceCheck
{
    public string Id => id;

    public string Title => id;

    public ComplianceCategory Category => category;

    public ComplianceSeverity Severity => severity;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        if (throws)
        {
            throw new InvalidOperationException("Rule broke its contract.");
        }

        return new ComplianceCheckResult { CheckId = id, Status = status, Detail = "stub" };
    }
}
