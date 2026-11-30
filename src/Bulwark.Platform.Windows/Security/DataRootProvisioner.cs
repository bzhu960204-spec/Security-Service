using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Platform.Windows.Safety;

using Windows.Win32;

namespace Bulwark.Platform.Windows.Security;

/// <summary>
/// ADR-0005 §2：所有者 Administrators；受保护的 DACL，只有 SYSTEM 与 Administrators 完全控制。
/// 根目录不存在（或是重解析点）时新建；已经存在时只有本来就受信任（判定标准与服务启动时的数据根检查相同）
/// 才接管，否则拒绝（<see cref="UntrustedDataRootException"/>）。接管后逐级重置已有子项；
/// 每一级在处理前都检查是否为重解析点，是则只删除链接本身（不枚举、不修改其目标）。
/// </summary>
public sealed class DataRootProvisioner : IDataRootProvisioner
{
    public static IReadOnlyList<string> SubdirectoryNames { get; } = ["config", "data", "logs", "backup"];

    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);

    public Task<bool> ProvisionAsync(string rootPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var root = Path.GetFullPath(rootPath);

        // 抢先创建目录的用户可能把管理员从 DACL 中移除：取得所有权需要 SeTakeOwnershipPrivilege
        using var takeOwnership = TokenPrivilegeScope.Enable(PInvoke.SE_TAKE_OWNERSHIP_NAME);

        var created = EnsureRealDirectory(root);

        // 不接管不受信任的根目录。它的所有者（抢先创建者）可以：
        // 1. 在检查与按路径改写安全描述符之间把目录换成联接，让安装程序递归改写、删除任意位置的文件；
        // 2. 事先打开一个带 WRITE_DAC 的句柄。句柄的权限在打开时确定，重置 DACL 后仍然有效，
        //    安装完成后就能把目录重新改成自己可写，再借 SYSTEM 写日志等操作实现任意写。
        // 两者都无法在“接管”方案中堵住，只能失败即关闭，由管理员确认后手动删除。
        // 受信任的根目录（本次新建，或上次安装留下）普通用户无法改动，以上两点都不成立
        var trust = TrustedPathInspector.InspectEntry(root, expectDirectory: true);
        if (!trust.IsTrusted)
        {
            throw new UntrustedDataRootException($"Data root '{root}' already exists and is not trusted; refusing to take it over: {trust.Reason}");
        }

        HardenDirectory(root);
        HardenDescendants(root, cancellationToken);

        foreach (var name in SubdirectoryNames)
        {
            var path = Path.Combine(root, name);
            EnsureRealDirectory(path);
            HardenDirectory(path);
        }

        return Task.FromResult(created);
    }

    internal static DirectorySecurity CreateDirectorySecurity()
    {
        var security = new DirectorySecurity();
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var identity in new[] { LocalSystem, Administrators })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                identity,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        return security;
    }

    private static FileSecurity CreateFileSecurity()
    {
        var security = new FileSecurity();
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var identity in new[] { LocalSystem, Administrators })
        {
            security.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, AccessControlType.Allow));
        }

        return security;
    }

    // 返回 true 表示原来不是真实目录（不存在 / 是重解析点 / 是文件），已重新创建
    private static bool EnsureRealDirectory(string path)
    {
        if (ReparsePoints.TryGetAttributes(path) is { } attributes)
        {
            if (ReparsePoints.IsReparsePoint(attributes))
            {
                ReparsePoints.DeleteLink(path, attributes);
            }
            else if (ReparsePoints.IsDirectory(attributes))
            {
                return false;
            }
            else
            {
                // 不修改属性：该名称可能是硬链接，属性与链接目标共享
                File.Delete(path);
            }
        }

        new DirectoryInfo(path).Create(CreateDirectorySecurity());
        return true;
    }

    // 子项在加固之后才会被枚举：此时父目录已只允许 SYSTEM 和管理员访问
    private static void HardenDescendants(string root, CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var child in ReparsePoints.ListChildren(directory))
            {
                var attributes = child.Attributes;
                if (ReparsePoints.IsReparsePoint(attributes))
                {
                    ReparsePoints.DeleteLink(child.FullName, attributes);
                }
                else if (ReparsePoints.IsDirectory(attributes))
                {
                    HardenDirectory(child.FullName);
                    pending.Push(child.FullName);
                }
                else if (FileLinks.GetLinkCount(child.FullName) > 1)
                {
                    // 硬链接：只删除这个名称，绝不修改其安全描述符（会作用到链接目标上）。
                    // 不清除只读属性（属性同样是共享的）；只读的硬链接删除失败时安装失败，即失败即关闭
                    File.Delete(child.FullName);
                }
                else
                {
                    HardenFile(child.FullName);
                }
            }
        }
    }

    // 先单独写所有者（取得所有权），成为所有者后才有权写 DACL。
    // 不能用 SetAccessControl：它会把可继承 ACE 传播到已有子项（含硬链接），见 SecurityDescriptorWriter
    private static void HardenDirectory(string path)
    {
        var ownerOnly = new DirectorySecurity();
        ownerOnly.SetOwner(Administrators);
        SecurityDescriptorWriter.WriteOwner(path, ownerOnly);
        SecurityDescriptorWriter.WriteOwnerAndProtectedDacl(path, CreateDirectorySecurity());
    }

    private static void HardenFile(string path)
    {
        var ownerOnly = new FileSecurity();
        ownerOnly.SetOwner(Administrators);
        SecurityDescriptorWriter.WriteOwner(path, ownerOnly);
        SecurityDescriptorWriter.WriteOwnerAndProtectedDacl(path, CreateFileSecurity());
    }
}
