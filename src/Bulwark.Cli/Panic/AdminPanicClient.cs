using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Panic;

internal sealed class AdminPanicClient : IAdminPanicClient
{
    public async Task<PanicResult> PanicAsync(string? reason, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // 连接超时 3 秒（默认）；调用超时是 ADR-0002 §6 的例外：撤销可能需要较长时间
        var options = new BulwarkClientOptions { Channel = PipeChannel.Admin };
        await using var connection = await BulwarkClient.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            return await connection.Admin.PanicAsync(new PanicRequest { Reason = reason }, timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Panic call timed out; the revert continues in the service.");
        }
    }
}
