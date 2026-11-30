using Bulwark.Contracts;

namespace Bulwark.Service.Ipc;

/// <summary>向所有已连接的客户端推送提示（ADR-0009 §4）。不阻塞、不抛出。</summary>
internal interface INotificationPublisher
{
    void Publish(ServerNotification notification);
}
