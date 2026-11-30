namespace Bulwark.Desktop.Notifications;

/// <summary>系统通知的显示方式（生产实现为托盘图标的气泡通知）。点击由托盘图标处理。</summary>
public interface INotificationDisplay
{
    void Show(string title, string text, bool critical);
}
