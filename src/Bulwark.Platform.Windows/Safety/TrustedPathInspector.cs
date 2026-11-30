using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Platform.Windows.FileSystem;

namespace Bulwark.Platform.Windows.Safety;

/// <summary>
/// ADR-0004 §2 “受信任的文件判定”：所有者是 SYSTEM / Administrators；DACL 中除 SYSTEM、Administrators、
/// TrustedInstaller 外没有任何主体有写入类权限；不是重解析点。只读取，不创建、不修改任何东西。
/// </summary>
public static class TrustedPathInspector
{
    private const string LocalSystemSid = "S-1-5-18";
    private const string AdministratorsSid = "S-1-5-32-544";
    private const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    // 按原始访问掩码判断，包含通用权限位：ACE 中可能直接存放 GENERIC_WRITE / GENERIC_ALL
    private const int WriteMask =
        0x0002 // WriteData / CreateFiles
        | 0x0004 // AppendData / CreateDirectories
        | 0x0010 // WriteExtendedAttributes
        | 0x0040 // DeleteSubdirectoriesAndFiles
        | 0x0100 // WriteAttributes
        | 0x10000 // Delete
        | 0x40000 // ChangePermissions (WRITE_DAC)
        | 0x80000 // TakeOwnership (WRITE_OWNER)
        | 0x10000000 // GENERIC_ALL
        | 0x40000000; // GENERIC_WRITE

    private static readonly HashSet<string> AllowedOwners = [LocalSystemSid, AdministratorsSid];
    private static readonly HashSet<string> AllowedWriters = [LocalSystemSid, AdministratorsSid, TrustedInstallerSid];

    public static TrustResult Inspect(string filePath, IReadOnlyList<string> directoriesToCheck)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(directoriesToCheck);

        // 先检查目录：目录不可信时文件本身的检查结果没有意义
        foreach (var directory in directoriesToCheck)
        {
            var result = InspectEntry(directory, expectDirectory: true);
            if (!result.IsTrusted)
            {
                return result;
            }
        }

        return InspectEntry(filePath, expectDirectory: false);
    }

    /// <summary>检查单个文件或目录（不存在、无法读取都视为不受信任）。</summary>
    internal static TrustResult InspectEntry(string path, bool expectDirectory)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (!TryProbe(path, out var found))
        {
            return TrustResult.Untrusted($"不受信任：无法读取 {name}");
        }

        if (found is not { } attributes)
        {
            return TrustResult.Untrusted($"不受信任：{name} 不存在");
        }

        if (ReparsePoints.IsReparsePoint(attributes))
        {
            return TrustResult.Untrusted($"不受信任：{name} 是符号链接或目录联接");
        }

        if (ReparsePoints.IsDirectory(attributes) != expectDirectory)
        {
            return TrustResult.Untrusted($"不受信任：{name} 的类型不正确");
        }

        FileSystemSecurity security;
        try
        {
            security = expectDirectory
                ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
                : new FileInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
        {
            return TrustResult.Untrusted($"不受信任：无法读取 {name} 的权限");
        }

        return InspectSecurity(name, security);
    }

    internal static TrustResult InspectSecurity(string name, FileSystemSecurity security)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier))?.Value;
        if (owner is null || !AllowedOwners.Contains(owner))
        {
            return TrustResult.Untrusted($"不受信任：{name} 的所有者不是 SYSTEM 或 Administrators");
        }

        foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            // 拒绝类 ACE 只会减少权限；只继承给子项的 ACE 不作用于该对象本身
            if (rule.AccessControlType != AccessControlType.Allow
                || (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0)
            {
                continue;
            }

            if (((int)rule.FileSystemRights & WriteMask) != 0 && !AllowedWriters.Contains(rule.IdentityReference.Value))
            {
                return TrustResult.Untrusted($"不受信任：{rule.IdentityReference.Value} 对 {name} 有写入权限");
            }
        }

        return TrustResult.Trusted;
    }

    /// <summary>
    /// 读取路径本身（不跟随链接）的属性。返回 false 表示无法确定（例如无权读取）：
    /// 安全上限的输入读不到时不能让服务启动失败，而是按更严格的结果处理（ADR-0006 §1）。
    /// </summary>
    internal static bool TryProbe(string path, out FileAttributes? attributes)
    {
        try
        {
            attributes = ReparsePoints.TryGetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            attributes = null;
            return false;
        }
    }
}
