using Bulwark.Contracts;

namespace Bulwark.Desktop.Services;

public sealed class ServerNotificationEventArgs : EventArgs
{
    public ServerNotificationEventArgs(ServerNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        Notification = notification;
    }

    /// <summary>只是提示，不含业务数据；收到后重新查询（ADR-0009 §4）。</summary>
    public ServerNotification Notification { get; }
}
