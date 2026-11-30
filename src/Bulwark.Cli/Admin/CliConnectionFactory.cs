using Bulwark.Ipc;

namespace Bulwark.Cli.Admin;

internal sealed class CliConnectionFactory : ICliConnectionFactory
{
    public Task<IBulwarkConnection> ConnectAsync(PipeChannel channel, bool development, CancellationToken cancellationToken) =>
        BulwarkClient.ConnectAsync(new BulwarkClientOptions { Channel = channel, Development = development }, cancellationToken);
}
