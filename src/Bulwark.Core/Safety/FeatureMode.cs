namespace Bulwark.Core.Safety;

/// <summary>功能的运行模式（ADR-0004 §1）。代码中的默认值一律是 Audit。</summary>
public enum FeatureMode
{
    Disabled = 0,
    Audit = 1,
    Learn = 2,
    Enforce = 3,
}
