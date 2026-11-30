using Bulwark.Core.Autostart;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>Run、RunOnce、Policies\Explorer\Run（ADR-0011 §2.1）。</summary>
internal sealed class RunKeyCollector : IAutostartLocationCollector
{
    private const string RunPath = @"Microsoft\Windows\CurrentVersion\Run";
    private const string RunOncePath = @"Microsoft\Windows\CurrentVersion\RunOnce";
    private const string PolicyRunPath = @"Microsoft\Windows\CurrentVersion\Policies\Explorer\Run";
    private const string ApprovedPath = @"Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public string Name => "run-keys";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } =
    [
        (AutostartKind.RegistryRun, AutostartScope.Machine),
        (AutostartKind.RegistryRunOnce, AutostartScope.Machine),
        (AutostartKind.PolicyRun, AutostartScope.Machine),
        (AutostartKind.RegistryRun, AutostartScope.User),
        (AutostartKind.RegistryRunOnce, AutostartScope.User),
        (AutostartKind.PolicyRun, AutostartScope.User),
    ];

    public string FailureReason => "无法读取注册表启动项";

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        Collect(context, result, cancellationToken);
        return Task.CompletedTask;
    }

    private static void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        var machine = context.MachineExpander;
        result.Read(AutostartKind.RegistryRun, AutostartScope.Machine, null, "无法读取本机的 Run 键", entries =>
        {
            using var hklm64 = RegistryLocations.LocalMachine(RegistryView.Registry64);
            using var hklm32 = RegistryLocations.LocalMachine(RegistryView.Registry32);
            var approved64 = RegistryLocations.ReadValues(hklm64, @"SOFTWARE\" + ApprovedPath + "Run");
            var approved32 = RegistryLocations.ReadValues(hklm64, @"SOFTWARE\" + ApprovedPath + "Run32");
            ReadMachine(context, machine, hklm64, RegistryView.Registry64, AutostartKind.RegistryRun, RunPath, approved64, entries);
            ReadMachine(context, machine, hklm32, RegistryView.Registry32, AutostartKind.RegistryRun, RunPath, approved32, entries);
        });
        result.Read(AutostartKind.RegistryRunOnce, AutostartScope.Machine, null, "无法读取本机的 RunOnce 键", entries =>
        {
            using var hklm64 = RegistryLocations.LocalMachine(RegistryView.Registry64);
            using var hklm32 = RegistryLocations.LocalMachine(RegistryView.Registry32);
            ReadMachine(context, machine, hklm64, RegistryView.Registry64, AutostartKind.RegistryRunOnce, RunOncePath, null, entries);
            ReadMachine(context, machine, hklm32, RegistryView.Registry32, AutostartKind.RegistryRunOnce, RunOncePath, null, entries);
        });
        result.Read(AutostartKind.PolicyRun, AutostartScope.Machine, null, "无法读取本机的策略 Run 键", entries =>
        {
            using var hklm64 = RegistryLocations.LocalMachine(RegistryView.Registry64);
            ReadMachine(context, machine, hklm64, RegistryView.Registry64, AutostartKind.PolicyRun, PolicyRunPath, null, entries);
        });

        foreach (var user in context.Users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var expander = context.ExpanderFor(user);
            result.Read(AutostartKind.RegistryRun, AutostartScope.User, user.Sid, RegistryLocations.UserHiveFailure, entries =>
            {
                using var userRoot = RegistryLocations.OpenUserRoot(user.Sid);
                var approved = RegistryLocations.ReadValues(userRoot, @"Software\" + ApprovedPath + "Run");
                ReadUser(context, expander, userRoot, user.Sid, AutostartKind.RegistryRun, RunPath, approved, entries);
            });
            result.Read(AutostartKind.RegistryRunOnce, AutostartScope.User, user.Sid, RegistryLocations.UserHiveFailure, entries =>
            {
                using var userRoot = RegistryLocations.OpenUserRoot(user.Sid);
                ReadUser(context, expander, userRoot, user.Sid, AutostartKind.RegistryRunOnce, RunOncePath, null, entries);
            });
            result.Read(AutostartKind.PolicyRun, AutostartScope.User, user.Sid, RegistryLocations.UserHiveFailure, entries =>
            {
                using var userRoot = RegistryLocations.OpenUserRoot(user.Sid);
                ReadUser(context, expander, userRoot, user.Sid, AutostartKind.PolicyRun, PolicyRunPath, null, entries);
            });
        }
    }

    private static void ReadMachine(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        RegistryKey hklm,
        RegistryView view,
        AutostartKind kind,
        string path,
        Dictionary<string, object?>? approved,
        List<AutostartEntry> entries)
    {
        var subPath = @"SOFTWARE\" + path;
        ReadValues(context, expander, hklm, subPath, RegistryLocations.MachineLocation(subPath, view), kind, AutostartScope.Machine, null, approved, entries);
    }

    private static void ReadUser(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        RegistryKey userRoot,
        string sid,
        AutostartKind kind,
        string path,
        Dictionary<string, object?>? approved,
        List<AutostartEntry> entries)
    {
        var subPath = @"Software\" + path;
        ReadValues(context, expander, userRoot, subPath, RegistryLocations.UserLocation(sid, subPath), kind, AutostartScope.User, sid, approved, entries);
    }

    // approved 为 null：该位置始终启用（RunOnce、策略 Run）
    private static void ReadValues(
        AutostartCollectionContext context,
        UserEnvironmentExpander expander,
        RegistryKey root,
        string subPath,
        string location,
        AutostartKind kind,
        AutostartScope scope,
        string? sid,
        Dictionary<string, object?>? approved,
        List<AutostartEntry> entries)
    {
        using var key = root.OpenSubKey(subPath, writable: false);
        if (key is null)
        {
            return;
        }

        foreach (var name in key.GetValueNames())
        {
            // 只有字符串值会被执行
            if (RegistryLocations.GetRawString(key, name) is not { } command || string.IsNullOrWhiteSpace(command))
            {
                continue;
            }

            var enabled = approved is null || StartupApproved.IsEnabled(approved.GetValueOrDefault(name));
            var image = context.Resolve(expander.Expand(command));
            entries.Add(AutostartSourceResult.Entry(kind, scope, sid, location, name, command, image, enabled));
        }
    }
}
