using System.ComponentModel;
using System.Runtime.InteropServices;

using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace Bulwark.Platform.Windows.FileSystem;

/// <summary>
/// 硬链接检测。对硬链接修改所有者或 DACL 会作用到同一个文件的所有名称上：
/// 攻击者可以在待加固的目录中放一个指向系统文件的硬链接，借安装程序改写系统文件的权限。
/// </summary>
internal static class FileLinks
{
    // FILE_READ_ATTRIBUTES：父目录授予 FILE_LIST_DIRECTORY 时总能获得，不需要文件本身的 DACL 允许
    private const uint FileReadAttributes = 0x0080;

    /// <summary>文件的硬链接数（不跟随重解析点）。</summary>
    public static uint GetLinkCount(string path)
    {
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
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "CreateFile failed");
        }

        if (!PInvoke.GetFileInformationByHandle(handle, out var information))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetFileInformationByHandle failed");
        }

        return information.nNumberOfLinks;
    }

    /// <summary>仅供测试构造攻击场景（.NET 没有创建硬链接的托管 API）。</summary>
    internal static void CreateHardLink(string linkPath, string existingFile)
    {
        if (!PInvoke.CreateHardLink(linkPath, existingFile))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "CreateHardLink failed");
        }
    }
}
