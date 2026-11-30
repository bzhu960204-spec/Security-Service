using Bulwark.Contracts;

namespace Bulwark.Cli.Status;

/// <summary>连接用户管道读取服务信息。连接或校验失败时抛出 BulwarkRpcException / ServerIdentityException。</summary>
internal interface IServerInfoProbe
{
    Task<ServerInfo> GetServerInfoAsync(bool development, CancellationToken cancellationToken);

    Task<SafetyStatus> GetSafetyStatusAsync(bool development, CancellationToken cancellationToken);
}
