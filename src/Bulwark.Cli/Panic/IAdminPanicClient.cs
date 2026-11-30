using Bulwark.Contracts;

namespace Bulwark.Cli.Panic;

/// <summary>通过管理员管道调用 <c>admin.Panic</c>。连接失败抛出 BulwarkRpcException / ServerIdentityException；超过 <paramref name="timeout"/> 抛出 TimeoutException。</summary>
internal interface IAdminPanicClient
{
    Task<PanicResult> PanicAsync(string? reason, TimeSpan timeout, CancellationToken cancellationToken);
}
