namespace Bulwark.Core.Activity;

/// <summary>Sysmon 当前配置是否为壁垒推荐配置（ADR-0012 §1）。</summary>
public enum SysmonConfigState
{
    Recommended,
    Other,

    /// <summary>没有配置变更事件（ID 16）、日志不可读或推荐配置文件不存在。</summary>
    Unknown,
}
