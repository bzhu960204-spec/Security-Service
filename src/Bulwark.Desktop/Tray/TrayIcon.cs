using System.Drawing;
using System.Windows.Forms;

namespace Bulwark.Desktop.Tray;

/// <summary>系统托盘图标（WinForms NotifyIcon，ADR-0008 §8）。双击或“打开壁垒”显示主窗口，“退出”结束程序。</summary>
internal sealed class TrayIcon : IDisposable
{
    // Windows 10 起由系统决定通知显示时长，这个值只用于更早的系统
    private const int NotificationTimeoutMilliseconds = 10_000;

    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private bool _disposed;

    public TrayIcon()
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("打开壁垒", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add("退出", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "壁垒",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _icon.BalloonTipClicked += (_, _) => NotificationClicked?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? ExitRequested;

    /// <summary>用户点击了 <see cref="ShowNotification"/> 显示的通知。</summary>
    public event EventHandler? NotificationClicked;

    /// <summary>托盘气泡通知，Windows 10/11 上显示为系统通知（T1.13）。必须在 UI 线程上调用。</summary>
    public void ShowNotification(string title, string text, bool critical)
    {
        if (_disposed)
        {
            return;
        }

        _icon.ShowBalloonTip(NotificationTimeoutMilliseconds, title, text, critical ? ToolTipIcon.Error : ToolTipIcon.Warning);
    }

    /// <summary>先隐藏再释放，否则进程退出后托盘区会残留图标。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
