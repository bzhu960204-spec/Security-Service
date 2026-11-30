namespace Bulwark.Contracts;

/// <summary>管理员命令的执行结果，由 Cli 退出码映射而来（ADR-0009 §5.2）。</summary>
public enum AdminCommandOutcome
{
    Succeeded,
    PartiallySucceeded,
    Cancelled,
    Denied,
    ServiceUnavailable,
    Failed,
}
