namespace Bulwark.Contracts;

/// <summary>用户管道只允许快速扫描和全盘扫描；自定义路径扫描只在管理员管道（ADR-0009 §6）。</summary>
public enum DefenderScanKind
{
    Quick,
    Full,
}
