namespace Bulwark.Contracts;

/// <summary>界面可以经 UAC 发起的管理员命令白名单（ADR-0009 §5.2）。只有这里列出的命令可以被构造。</summary>
public enum AdminCommand
{
    Panic,
    SetFeatureMode,
    RestartFeature,
    DefenderCustomScan,
    ComplianceFix,
    RevertMutation,
    AllowAutostartChange,
}
