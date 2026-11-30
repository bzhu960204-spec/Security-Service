namespace Bulwark.Contracts;

/// <summary>客户端实现，服务端调用（JSON-RPC 通知，没有返回值）。线路名前缀 client.（ADR-0009 §4）。</summary>
public interface IClientCallbacks
{
    Task OnServerNotificationAsync(ServerNotification notification);
}
