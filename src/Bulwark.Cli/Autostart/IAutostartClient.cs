using Bulwark.Contracts;

namespace Bulwark.Cli.Autostart;

/// <summary>通过用户管道读取自启动项。连接或调用失败时抛出 BulwarkRpcException / ServerIdentityException。</summary>
internal interface IAutostartClient
{
    Task<AutostartListInfo> GetEntriesAsync(bool development, CancellationToken cancellationToken);
}
