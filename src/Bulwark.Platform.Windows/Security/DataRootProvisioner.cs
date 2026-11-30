using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Platform.Windows.FileSystem;

using Windows.Win32;

namespace Bulwark.Platform.Windows.Security;

/// <summary>
/// ADR-0005 §2：所有者 Administrators；受保护的 DACL，只有 SYSTEM 与 Administrators 完全控制。
/// 已存在的目录先取得所有权再重置 DACL，并逐级处理已有子项；每一级在处理前都检查是否为重解析点，
/// 是则只删除链接本身（不枚举、不修改其目标）。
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
                File.SetAttributes(path, FileAttributes.Normal);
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
                else
                {
                    HardenFile(child.FullName);
                }
            }
        }
    }

    // 先单独写所有者（取得所有权），成为所有者后才有权写 DACL
    private static void HardenDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        var ownerOnly = new DirectorySecurity();
        ownerOnly.SetOwner(Administrators);
        directory.SetAccessControl(ownerOnly);
        directory.SetAccessControl(CreateDirectorySecurity());
    }

    private static void HardenFile(string path)
    {
        var file = new FileInfo(path);
        var ownerOnly = new FileSecurity();
        ownerOnly.SetOwner(Administrators);
        file.SetAccessControl(ownerOnly);
        file.SetAccessControl(CreateFileSecurity());
    }
}
