namespace Bulwark.Contracts;

/// <summary>功能模式。与 Core 中的同名枚举分开定义（ADR-0001）。</summary>
public enum FeatureMode
{
    Disabled,
    Audit,
    Learn,
    Enforce,
}
