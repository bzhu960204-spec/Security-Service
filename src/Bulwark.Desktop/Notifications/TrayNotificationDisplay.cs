using System.Windows.Threading;

using Bulwark.Desktop.Tray;

namespace Bulwark.Desktop.Notifications;

/// <summary>用托盘图标显示系统通知。通知可能来自后台线程，转到 UI 线程后再显示。</summary>
internal sealed class TrayNotificationDisplay : INotificationDisplay
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<TrayIcon?> _tray;

    public TrayNotificationDisplay(Dispatcher dispatcher, Func<TrayIcon?> tray)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(tray);
        _dispatcher = dispatcher;
        _tray = tray;
    }

    public void Show(string title, string text, bool critical) =>
        _dispatcher.InvokeAsync(() => _tray()?.ShowNotification(title, text, critical));
}
