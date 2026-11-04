using System.Drawing;
using System.Windows.Forms;

namespace Bulwark.Desktop.Tray;

/// <summary>系统托盘图标（WinForms NotifyIcon，ADR-0008 §8）。双击或“打开壁垒”显示主窗口，“退出”结束程序。</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;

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
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? ExitRequested;

    /// <summary>先隐藏再释放，否则进程退出后托盘区会残留图标。</summary>
    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
