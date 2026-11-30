using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Boot;

internal sealed class BootClient : IBootClient
{
    public async Task<BootPerformanceInfo> GetAsync(int count, bool development, CancellationToken cancellationToken)
    {
        await using var connection = await BulwarkClient.ConnectAsync(
            new BulwarkClientOptions { Channel = PipeChannel.User, Development = development },
            cancellationToken).ConfigureAwait(false);
        return await connection.User.GetBootPerformanceAsync(new BootPerformanceRequest { Count = count }, cancellationToken).ConfigureAwait(false);
    }
}
