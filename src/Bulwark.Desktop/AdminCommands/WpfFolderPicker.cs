using System.Windows;
using System.Windows.Threading;

using Microsoft.Win32;

namespace Bulwark.Desktop.AdminCommands;

/// <summary>WPF 的 <see cref="OpenFolderDialog"/>，总是在 UI 线程上显示。</summary>
internal sealed class WpfFolderPicker : IFolderPicker
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<Window?> _owner;

    public WpfFolderPicker(Dispatcher dispatcher, Func<Window?> owner)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(owner);
        _dispatcher = dispatcher;
        _owner = owner;
    }

    public async Task<string?> PickFolderAsync(CancellationToken cancellationToken) =>
        await _dispatcher.InvokeAsync(
            () =>
            {
                var dialog = new OpenFolderDialog { Title = "选择要扫描的文件夹", Multiselect = false };
                var owner = _owner();
                var accepted = owner is { IsVisible: true } ? dialog.ShowDialog(owner) : dialog.ShowDialog();
                return accepted == true ? dialog.FolderName : null;
            },
            DispatcherPriority.Normal,
            cancellationToken);
}
