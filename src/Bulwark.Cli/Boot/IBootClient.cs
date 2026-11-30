using Bulwark.Contracts;

namespace Bulwark.Cli.Boot;

/// <summary>通过用户管道读取开机耗时。连接或调用失败时抛出 BulwarkRpcException / ServerIdentityException。</summary>
internal interface IBootClient
{
    Task<BootPerformanceInfo> GetAsync(int count, bool development, CancellationToken cancellationToken);
}
