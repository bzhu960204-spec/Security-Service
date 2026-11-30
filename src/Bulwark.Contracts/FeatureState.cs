namespace Bulwark.Contracts;

/// <summary>功能运行状态。与 Core 中的同名枚举分开定义（ADR-0001）。</summary>
public enum FeatureState
{
    Disabled,
    Running,
    Faulted,
    Stopping,
}
