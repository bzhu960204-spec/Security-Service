namespace Bulwark.Core.Activity;

/// <summary>Sysmon 的检测结果（ADR-0012 §1）。</summary>
public enum SysmonState
{
    NotInstalled,

    /// <summary>已安装，但不是微软签名的版本：不读取其事件。</summary>
    Untrusted,
    Stopped,
    Running,
}
