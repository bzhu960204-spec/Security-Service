namespace Bulwark.Platform.Windows.FileSystem;

/// <summary><see cref="ILocalDirectoryInspector.Inspect"/> 的结果。只有 <see cref="Local"/> 表示可以使用。</summary>
public enum LocalDirectoryStatus
{
    /// <summary>本机磁盘上的普通目录，最终路径与给定路径相同。</summary>
    Local,

    NotFound,

    NotDirectory,

    /// <summary>目录本身是重解析点（符号链接、目录联接、挂载点）。</summary>
    ReparsePoint,

    /// <summary>网络驱动器，或最终路径指向网络位置。</summary>
    NetworkLocation,

    /// <summary>最终路径与给定路径不同（路径中间有重解析点、短文件名等）。</summary>
    Redirected,

    /// <summary>无法打开或无法确定最终路径。</summary>
    Unsupported,
}
