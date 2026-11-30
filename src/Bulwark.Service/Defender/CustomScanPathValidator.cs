using System.Buffers;

using Bulwark.Contracts;
using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Defender;

/// <summary>
/// 自定义扫描路径的服务端校验（ADR-0009 §5.2、T1.18/T1.19 评审 O4）。Desktop 的校验只是为了尽早拒绝；
/// 服务（SYSTEM）在自己的登录会话中解析盘符，因此在这里重新做格式校验，并按服务视角下的最终路径拒绝网络位置与重解析点。
/// </summary>
internal static class CustomScanPathValidator
{
    internal const string UnsupportedFolderText = "不支持该文件夹：只能扫描本机磁盘上的文件夹。";

    // 控制字符、通配符（Defender 会把 * ? 当作通配符）、盘符之后的冒号（备用数据流）等文件夹名中不可能出现的字符
    private static readonly SearchValues<char> ForbiddenChars = SearchValues.Create(
        "\"*:<>?|\0\u0001\u0002\u0003\u0004\u0005\u0006\a\b\t\n\v\f\r\u000e\u000f\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001a\u001b\u001c\u001d\u001e\u001f/");

    /// <summary>通过时返回原路径；否则抛出 InvalidArgument。</summary>
    public static string Validate(string? path, ILocalDirectoryInspector inspector)
    {
        ArgumentNullException.ThrowIfNull(inspector);

        if (string.IsNullOrEmpty(path))
        {
            throw RpcErrors.InvalidArgument("缺少扫描路径。");
        }

        if (!HasValidFormat(path))
        {
            throw RpcErrors.InvalidArgument(UnsupportedFolderText);
        }

        LocalDirectoryStatus status;
        try
        {
            status = inspector.Inspect(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw RpcErrors.InvalidArgument(UnsupportedFolderText);
        }

        return status switch
        {
            LocalDirectoryStatus.Local => path,
            LocalDirectoryStatus.NotFound or LocalDirectoryStatus.NotDirectory => throw RpcErrors.InvalidArgument("该文件夹不存在。"),
            _ => throw RpcErrors.InvalidArgument(UnsupportedFolderText),
        };
    }

    /// <summary>
    /// 白名单：盘符开头的完整路径（ASCII 字母 + ":\"），长度不超过 260，Path.GetFullPath 后与原值序数相等。
    /// 拒绝 UNC、\\?\、\\.\、GetFullPath 原样保留的 \??\、相对路径、..、/ 以及其他需要规范化的路径。
    /// </summary>
    internal static bool HasValidFormat(string path)
    {
        if (path.Length > CustomScanRequest.MaxPathLength
            || path.Length < 3
            || !char.IsAsciiLetter(path[0])
            || path[1] != ':'
            || path[2] != '\\'
            || path.AsSpan(3).IndexOfAny(ForbiddenChars) >= 0)
        {
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        return string.Equals(fullPath, path, StringComparison.Ordinal);
    }
}
