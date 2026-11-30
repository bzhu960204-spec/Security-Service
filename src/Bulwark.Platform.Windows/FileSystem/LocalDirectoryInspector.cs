using System.Runtime.InteropServices;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Bulwark.Platform.Windows.FileSystem;

/// <summary>
/// 打开目录本身（不跟随最后一级的重解析点），按句柄的属性和最终路径（GetFinalPathNameByHandle）判断：
/// 拒绝重解析点、网络位置，以及最终路径与给定路径不同的目录（路径中间的链接、subst 等）。
/// 盘符按当前进程所在的登录会话解析：用户会话中的映射网络驱动器、subst 盘符在服务中不存在或指向别处（T1.18、T1.19 评审 O4）。
/// </summary>
public sealed class LocalDirectoryInspector : ILocalDirectoryInspector
{
    // FILE_READ_ATTRIBUTES：只读属性，不需要读取目录内容的权限
    private const uint FileReadAttributes = 0x0080;
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";
    private const int FinalPathBufferLength = 1024;

    public LocalDirectoryStatus Inspect(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (Path.GetPathRoot(path) is not { Length: > 0 } root)
        {
            return LocalDirectoryStatus.Unsupported;
        }

        switch (new DriveInfo(root).DriveType)
        {
            case DriveType.Network:
                return LocalDirectoryStatus.NetworkLocation;
            case DriveType.NoRootDirectory:
                return LocalDirectoryStatus.NotFound;
            case DriveType.Unknown:
                return LocalDirectoryStatus.Unsupported;
        }

        using var handle = PInvoke.CreateFile(
            path,
            FileReadAttributes,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS,
            null);
        if (handle.IsInvalid)
        {
            return (WIN32_ERROR)Marshal.GetLastPInvokeError() is WIN32_ERROR.ERROR_FILE_NOT_FOUND or WIN32_ERROR.ERROR_PATH_NOT_FOUND
                ? LocalDirectoryStatus.NotFound
                : LocalDirectoryStatus.Unsupported;
        }

        if (!PInvoke.GetFileInformationByHandle(handle, out var information))
        {
            return LocalDirectoryStatus.Unsupported;
        }

        var attributes = (FileAttributes)information.dwFileAttributes;
        if ((attributes & FileAttributes.Directory) == 0)
        {
            return LocalDirectoryStatus.NotDirectory;
        }

        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            return LocalDirectoryStatus.ReparsePoint;
        }

        Span<char> buffer = stackalloc char[FinalPathBufferLength];
        var length = PInvoke.GetFinalPathNameByHandle(
            handle,
            buffer,
            GETFINALPATHNAMEBYHANDLE_FLAGS.FILE_NAME_NORMALIZED | GETFINALPATHNAMEBYHANDLE_FLAGS.VOLUME_NAME_DOS);
        if (length == 0 || length >= FinalPathBufferLength)
        {
            return LocalDirectoryStatus.Unsupported;
        }

        return Classify(path, buffer[..(int)length].ToString());
    }

    /// <summary>按最终路径分类；path 为给定路径，finalPath 为 GetFinalPathNameByHandle（VOLUME_NAME_DOS）的结果。</summary>
    internal static LocalDirectoryStatus Classify(string path, string finalPath)
    {
        if (finalPath.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase)
            || finalPath.StartsWith(@"\\", StringComparison.Ordinal) && !finalPath.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
        {
            return LocalDirectoryStatus.NetworkLocation;
        }

        if (!finalPath.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
        {
            return LocalDirectoryStatus.Unsupported;
        }

        var resolved = Path.TrimEndingDirectorySeparator(finalPath[ExtendedPrefix.Length..]);
        return string.Equals(resolved, Path.TrimEndingDirectorySeparator(path), StringComparison.OrdinalIgnoreCase)
            ? LocalDirectoryStatus.Local
            : LocalDirectoryStatus.Redirected;
    }
}
