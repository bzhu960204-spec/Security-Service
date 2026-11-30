using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Compliance;

internal sealed class ComplianceClient : IComplianceClient
{
    public async Task<ComplianceReportInfo?> GetReportAsync(bool development, CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(development, cancellationToken).ConfigureAwait(false);
        return await connection.User.GetComplianceReportAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ComplianceReportInfo> RunAsync(bool development, CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(development, cancellationToken).ConfigureAwait(false);
        return await connection.User.RunComplianceCheckAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<IBulwarkConnection> ConnectAsync(bool development, CancellationToken cancellationToken) =>
        BulwarkClient.ConnectAsync(new BulwarkClientOptions { Channel = PipeChannel.User, Development = development }, cancellationToken);
}
