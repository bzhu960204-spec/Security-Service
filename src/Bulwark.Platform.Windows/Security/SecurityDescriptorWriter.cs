using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;

using Windows.Win32;
using Windows.Win32.Security;

namespace Bulwark.Platform.Windows.Security;

/// <summary>
/// 按路径写入文件 / 目录的安全描述符，<b>不</b>向已有子项传播可继承 ACE。
/// .NET 的 SetAccessControl 底层是 SetNamedSecurityInfo，设置目录 DACL 时会自动改写所有已有子项的继承 ACE；
/// 子项中如果有指向外部文件的硬链接，外部文件的 DACL 就会被改写。SetFileSecurity 不做这种传播。
/// </summary>
internal static class SecurityDescriptorWriter
{
    /// <summary>只写所有者（取得所有权）。需要 SeTakeOwnershipPrivilege 或 WRITE_OWNER 权限。</summary>
    public static void WriteOwner(string path, FileSystemSecurity security) =>
        Write(path, security, OBJECT_SECURITY_INFORMATION.OWNER_SECURITY_INFORMATION);

    /// <summary>写所有者和受保护的 DACL。</summary>
    public static void WriteOwnerAndProtectedDacl(string path, FileSystemSecurity security) =>
        Write(
            path,
            security,
            OBJECT_SECURITY_INFORMATION.OWNER_SECURITY_INFORMATION
                | OBJECT_SECURITY_INFORMATION.DACL_SECURITY_INFORMATION
                | OBJECT_SECURITY_INFORMATION.PROTECTED_DACL_SECURITY_INFORMATION);

    private static unsafe void Write(string path, FileSystemSecurity security, OBJECT_SECURITY_INFORMATION information)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(security);

        var descriptor = security.GetSecurityDescriptorBinaryForm();
        fixed (byte* pointer = descriptor)
        {
            if (!PInvoke.SetFileSecurity(path, information, new PSECURITY_DESCRIPTOR(pointer)))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "SetFileSecurity failed");
            }
        }
    }
}
