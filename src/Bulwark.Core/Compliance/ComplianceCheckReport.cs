namespace Bulwark.Core.Compliance;

/// <summary>一条检查及其结果。不序列化，只在服务内部使用。</summary>
public sealed record ComplianceCheckReport(IComplianceCheck Check, ComplianceCheckResult Result);
