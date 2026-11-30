using Bulwark.Core.Autostart;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>Winlogon 的 Shell / Userinit（ADR-0011 §2.1）。始终启用。</summary>
internal sealed class WinlogonCollector : IAutostartLocationCollector
{
    private const string MachinePath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string UserPath = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";

    public string Name => "winlogon";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } =
    [
        (AutostartKind.Winlogon, AutostartScope.Machine),
        (AutostartKind.Winlogon, AutostartScope.User),
    ];

    public string FailureReason => "无法读取 Winlogon 设置";

    /// <summary>Userinit 等值是逗号分隔的列表：取第一个非空项解析。</summary>
    internal static string FirstListItem(string value)
    {
        foreach (var item in value.Split(','))
        {
            if (!string.IsNullOrWhiteSpace(item))
            {
                return item.Trim();
            }
        }

        return string.Empty;
    }

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        Collect(context, result, cancellationToken);
        return Task.CompletedTask;
    }

    private void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        result.Read(AutostartKind.Winlogon, AutostartScope.Machine, null, FailureReason, entries =>
        {
            using var hklm = RegistryLocations.LocalMachine(RegistryView.Registry64);
            using var key = hklm.OpenSubKey(MachinePath, writable: false);
            if (key is null)
            {
                return;
            }

            var expander = context.MachineExpander;
            foreach (var name in (string[])["Shell", "Userinit"])
            {
                Add(context, expander, key, AutostartScope.Machine, null, RegistryLocations.MachineLocation(MachinePath, RegistryView.Registry64), name, entries);
            }
        });

        foreach (var user in context.Users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Read(AutostartKind.Winlogon, AutostartScope.User, user.Sid, RegistryLocations.UserHiveFailure, entries =>
            {
                using var userRoot = RegistryLocations.OpenUserRoot(user.Sid);
                using var key = userRoot.OpenSubKey(UserPath, writable: false);
                if (key is not null)
                {
                    Add(context, context.ExpanderFor(user), key, AutostartScope.User, user.Sid, RegistryLocations.UserLocation(user.Sid, UserPath), "Shell", entries);
                }
            });
        }
    }

    private static void Add(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        RegistryKey key,
        AutostartScope scope,
        string? sid,
        string location,
        string name,
        List<AutostartEntry> entries)
    {
        if (RegistryLocations.GetRawString(key, name) is not { } command || string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        var image = context.Resolve(FirstListItem(expander.Expand(command)));
        entries.Add(AutostartSourceResult.Entry(AutostartKind.Winlogon, scope, sid, location, name, command, image, enabled: true));
    }
}
