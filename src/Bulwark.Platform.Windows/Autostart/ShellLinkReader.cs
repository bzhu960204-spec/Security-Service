using System.Runtime.InteropServices;

using Windows.Win32;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 只读读取快捷方式（.lnk）的目标与参数：STGM_READ 加载、SLGP_RAWPATH 取原始路径。
/// 不调用 Resolve（它可能访问网络或弹窗）。必须在 STA 线程上调用。
/// </summary>
internal static class ShellLinkReader
{
    // 命令行最长 32,767 个字符
    private const int BufferLength = 32768;

    /// <summary>目标为空表示快捷方式指向的不是文件（例如外壳项目或 MSI 广告快捷方式）。</summary>
    public static (string Target, string Arguments) Read(string path)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, STGM.STGM_READ);
            var buffer = new char[BufferLength];
            var findData = default(WIN32_FIND_DATAW);
            link.GetPath(buffer, ref findData, (uint)SLGP_FLAGS.SLGP_RAWPATH).ThrowOnFailure();
            var target = TerminatedString(buffer);
            Array.Clear(buffer);
            link.GetArguments(buffer);
            return (target, TerminatedString(buffer));
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    private static string TerminatedString(char[] buffer)
    {
        var end = Array.IndexOf(buffer, '\0');
        return new string(buffer, 0, end < 0 ? buffer.Length : end);
    }
}
