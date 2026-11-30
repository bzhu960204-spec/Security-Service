namespace Bulwark.Core.Compliance;

public sealed record ComplianceStatusChange(string CheckId, ComplianceStatus Before, ComplianceStatus After);
