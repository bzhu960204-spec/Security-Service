using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Autostart;

internal sealed class AutostartClient : IAutostartClient
{
    public async Task<AutostartListInfo> GetEntriesAsync(bool development, CancellationToken cancellationToken)
    {
        await using var connection = await BulwarkClient.ConnectAsync(
            new BulwarkClientOptions { Channel = PipeChannel.User, Development = development },
            cancellationToken).ConfigureAwait(false);
        return await connection.User.GetAutostartEntriesAsync(cancellationToken).ConfigureAwait(false);
    }
}
