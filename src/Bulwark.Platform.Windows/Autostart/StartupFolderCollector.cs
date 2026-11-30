using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.FileSystem;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 开始菜单“启动”文件夹（ADR-0011 §2.1）。.lnk 读取目标与参数；其他文件的命令就是文件完整路径；忽略 desktop.ini。
/// 文件夹本身或条目是重解析点时照常列出，但不跟随解析（ImagePath 为 null）。
/// </summary>
internal sealed class StartupFolderCollector : IAutostartLocationCollector
{
    internal const string ReparsePointDetail = "符号链接 / 目录联接，不跟随解析";

    private const string ApprovedPath = @"Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private const string UserShellFoldersPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
    private const string DefaultUserStartup = @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";

    public string Name => "startup-folders";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } =
    [
        (AutostartKind.StartupFolder, AutostartScope.Machine),
        (AutostartKind.StartupFolder, AutostartScope.User),
    ];

    public string FailureReason => "无法读取启动文件夹";

    public async Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        // 快捷方式需要 STA：整个采集器在专用 STA 线程上运行
        using var sta = new StaWorker("Bulwark autostart shell links");
        await sta.InvokeAsync(
            () =>
            {
                Collect(context, result, cancellationToken);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        result.Read(AutostartKind.StartupFolder, AutostartScope.Machine, null, "无法读取所有用户的启动文件夹", entries =>
        {
            using var hklm = RegistryLocations.LocalMachine(RegistryView.Registry64);
            var approved = RegistryLocations.ReadValues(hklm, @"SOFTWARE\" + ApprovedPath);
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup, Environment.SpecialFolderOption.DoNotVerify);
            if (folder.Length > 0)
            {
                ReadFolder(context, context.MachineExpander, folder, AutostartScope.Machine, null, approved, entries, cancellationToken);
            }
        });

        foreach (var user in context.Users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Read(AutostartKind.StartupFolder, AutostartScope.User, user.Sid, "无法读取该用户的启动文件夹", entries =>
            {
                var expander = context.ExpanderFor(user);
                using var userRoot = RegistryLocations.OpenUserRoot(user.Sid);
                var approved = RegistryLocations.ReadValues(userRoot, @"Software\" + ApprovedPath);
                string? configured;
                using (var shellFolders = userRoot.OpenSubKey(UserShellFoldersPath, writable: false))
                {
                    configured = shellFolders is null ? null : RegistryLocations.GetRawString(shellFolders, "Startup");
                }

                var folder = UserFolder(configured, user.ProfilePath, expander)
                    ?? throw new InvalidOperationException("The user's profile path is unknown.");
                ReadFolder(context, expander, folder, AutostartScope.User, user.Sid, approved, entries, cancellationToken);
            });
        }
    }

    /// <summary>User Shell Folders 的 Startup（用该用户的配置文件展开）；没有时用默认位置；都无法确定为 null。</summary>
    internal static string? UserFolder(string? configured, string? profilePath, UserEnvironmentExpander expander)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return expander.Expand(configured.Trim());
        }

        return string.IsNullOrEmpty(profilePath) ? null : $@"{profilePath.TrimEnd('\\')}\{DefaultUserStartup}";
    }

    private static void ReadFolder(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        string folder,
        AutostartScope scope,
        string? sid,
        Dictionary<string, object?> approved,
        List<AutostartEntry> entries,
        CancellationToken cancellationToken)
    {
        if (ReparsePoints.TryGetAttributes(folder) is not { } folderAttributes)
        {
            return;
        }

        var folderIsLink = ReparsePoints.IsReparsePoint(folderAttributes);
        foreach (var child in ReparsePoints.ListChildren(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = child.Attributes;
            var isLink = folderIsLink || ReparsePoints.IsReparsePoint(attributes);
            if ((ReparsePoints.IsDirectory(attributes) && !isLink)
                || string.Equals(child.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var enabled = StartupApproved.IsEnabled(approved.GetValueOrDefault(child.Name));
            entries.Add(isLink
                ? AutostartSourceResult.Entry(AutostartKind.StartupFolder, scope, sid, folder, child.Name, child.FullName, null, enabled, ReparsePointDetail)
                : ReadFile(context, expander, folder, child.FullName, child.Name, scope, sid, enabled));
        }
    }

    private static AutostartEntry ReadFile(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        string folder,
        string path,
        string name,
        AutostartScope scope,
        string? sid,
        bool enabled)
    {
        if (!name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return AutostartSourceResult.Entry(
                AutostartKind.StartupFolder, scope, sid, folder, name, path, context.Resolve($"\"{path}\""), enabled);
        }

        string target;
        string arguments;
        try
        {
            (target, arguments) = ShellLinkReader.Read(path);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 单个条目解析失败不算位置失败（ADR-0011 §2.3）
            return AutostartSourceResult.Entry(AutostartKind.StartupFolder, scope, sid, folder, name, path, null, enabled, "无法读取快捷方式");
        }

        if (target.Length == 0)
        {
            return AutostartSourceResult.Entry(AutostartKind.StartupFolder, scope, sid, folder, name, path, null, enabled, "快捷方式的目标不是文件");
        }

        var command = arguments.Length == 0 ? target : $"{Quote(target)} {arguments}";
        var image = context.Resolve($"\"{expander.Expand(target).Trim('"')}\" {expander.Expand(arguments)}");
        return AutostartSourceResult.Entry(AutostartKind.StartupFolder, scope, sid, folder, name, command, image, enabled);
    }

    private static string Quote(string path) => path.Contains(' ', StringComparison.Ordinal) && !path.StartsWith('"') ? $"\"{path}\"" : path;
}
