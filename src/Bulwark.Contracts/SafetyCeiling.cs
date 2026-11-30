namespace Bulwark.Contracts;

/// <summary>安全上限。与 Core 中的同名枚举分开定义（ADR-0001）。</summary>
public enum SafetyCeiling
{
    Off,
    ObserveOnly,
    Full,
}
