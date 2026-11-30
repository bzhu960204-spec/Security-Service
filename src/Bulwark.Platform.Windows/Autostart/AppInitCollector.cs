using Bulwark.Core.Autostart;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>AppInit_DLLs（64 位与 32 位视图，ADR-0011 §2.1）。LoadAppInit_DLLs == 0（或不存在）时 Enabled = false。</summary>
internal sealed class AppInitCollector : IAutostartLocationCollector
{
    private const string WindowsPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows";
    private const string ValueName = "AppInit_DLLs";

    public string Name => "appinit";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } = [(AutostartKind.AppInitDlls, AutostartScope.Machine)];

    public string FailureReason => "无法读取 AppInit_DLLs 设置";

    /// <summary>AppInit_DLLs 是以空格或逗号分隔的列表：取第一个 DLL。</summary>
    internal static string FirstDll(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end < 0 ? trimmed[1..] : trimmed[1..end];
        }

        var separator = trimmed.IndexOfAny([' ', ',']);
        return separator < 0 ? trimmed : trimmed[..separator];
    }

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        Collect(context, result, cancellationToken);
        return Task.CompletedTask;
    }

    private void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        result.Read(AutostartKind.AppInitDlls, AutostartScope.Machine, null, FailureReason, entries =>
        {
            foreach (var view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
            {
                using var hklm = RegistryLocations.LocalMachine(view);
                using var key = hklm.OpenSubKey(WindowsPath, writable: false);
                if (key is null || RegistryLocations.GetRawString(key, ValueName) is not { } command || string.IsNullOrWhiteSpace(command))
                {
                    continue;
                }

                var enabled = key.GetValue("LoadAppInit_DLLs") is int load && load != 0;
                var first = FirstDll(context.MachineExpander.Expand(command));
                var image = first.Length == 0 ? null : context.Resolve($"\"{first}\"");
                entries.Add(AutostartSourceResult.Entry(
                    AutostartKind.AppInitDlls,
                    AutostartScope.Machine,
                    null,
                    RegistryLocations.MachineLocation(WindowsPath, view),
                    ValueName,
                    command,
                    image,
                    enabled,
                    enabled ? null : "LoadAppInit_DLLs 为 0，不会加载"));
            }
        });
    }
}
