using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Status;

internal sealed class ServerInfoProbe : IServerInfoProbe
{
    public async Task<ServerInfo> GetServerInfoAsync(bool development, CancellationToken cancellationToken)
    {
        var options = new BulwarkClientOptions { Channel = PipeChannel.User, Development = development };
        await using var connection = await BulwarkClient.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        return await connection.User.GetServerInfoAsync(cancellationToken).ConfigureAwait(false);
    }
}
