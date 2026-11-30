using Bulwark.Core.Autostart;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>Image File Execution Options 中有 Debugger 值的子键（64 位与 32 位视图，ADR-0011 §2.1）。始终启用。</summary>
internal sealed class ImageHijackCollector : IAutostartLocationCollector
{
    private const string IfeoPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";

    public string Name => "image-hijack";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } = [(AutostartKind.ImageHijack, AutostartScope.Machine)];

    public string FailureReason => "无法读取映像劫持（IFEO）设置";

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        Collect(context, result, cancellationToken);
        return Task.CompletedTask;
    }

    private void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        result.Read(AutostartKind.ImageHijack, AutostartScope.Machine, null, FailureReason, entries =>
        {
            foreach (var view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
            {
                using var hklm = RegistryLocations.LocalMachine(view);
                using var ifeo = hklm.OpenSubKey(IfeoPath, writable: false);
                if (ifeo is null)
                {
                    continue;
                }

                foreach (var name in ifeo.GetSubKeyNames())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var key = ifeo.OpenSubKey(name, writable: false);
                    if (key is null || RegistryLocations.GetRawString(key, "Debugger") is not { } command || string.IsNullOrWhiteSpace(command))
                    {
                        continue;
                    }

                    var location = RegistryLocations.MachineLocation($@"{IfeoPath}\{name}", view);
                    var image = context.Resolve(context.MachineExpander.Expand(command));
                    entries.Add(AutostartSourceResult.Entry(
                        AutostartKind.ImageHijack, AutostartScope.Machine, null, location, name, command, image, enabled: true, $"启动 {name} 时改为运行此调试器"));
                }
            }
        });
    }
}
