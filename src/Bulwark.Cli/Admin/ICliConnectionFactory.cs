using Bulwark.Ipc;

namespace Bulwark.Cli.Admin;

/// <summary>Cli 连接服务的唯一入口；测试中替换。</summary>
internal interface ICliConnectionFactory
{
    /// <summary>development 为 true 时使用 Dev 管道（并跳过服务端身份校验，见 <see cref="BulwarkClientOptions.Development"/>）。</summary>
    Task<IBulwarkConnection> ConnectAsync(PipeChannel channel, bool development, CancellationToken cancellationToken);
}
