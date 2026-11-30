namespace Bulwark.Contracts;

/// <summary>管理员自定义路径扫描。服务端以自己的视角完整校验路径（ADR-0009 §5.2）。</summary>
public sealed record CustomScanRequest
{
    public const int MaxPathLength = 260;

    /// <summary>盘符开头的完整路径（X:\…），必须是本机磁盘上已存在的目录。</summary>
    public required string Path { get; init; }
}
