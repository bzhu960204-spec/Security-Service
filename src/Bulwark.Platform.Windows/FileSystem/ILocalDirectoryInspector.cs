namespace Bulwark.Platform.Windows.FileSystem;

/// <summary>以当前进程（服务中为 SYSTEM）的视角判断目录是否是本机磁盘上的普通目录（ADR-0009 §5.2、T1.2）。</summary>
public interface ILocalDirectoryInspector
{
    /// <param name="path">已经格式校验过的盘符开头的完整路径。</param>
    LocalDirectoryStatus Inspect(string path);
}
