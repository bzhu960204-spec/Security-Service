using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Status;

internal sealed class ServerInfoProbe : IServerInfoProbe
{
    public async Task<ServerInfo> GetServerInfoAsync(bool development, CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(development, cancellationToken).ConfigureAwait(false);
        return await connection.User.GetServerInfoAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<SafetyStatus> GetSafetyStatusAsync(bool development, CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(development, cancellationToken).ConfigureAwait(false);
        return await connection.User.GetSafetyStatusAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<IBulwarkConnection> ConnectAsync(bool development, CancellationToken cancellationToken) =>
        BulwarkClient.ConnectAsync(new BulwarkClientOptions { Channel = PipeChannel.User, Development = development }, cancellationToken);
}
