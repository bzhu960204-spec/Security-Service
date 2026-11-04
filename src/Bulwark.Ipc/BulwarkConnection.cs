using System.IO.Pipes;

using Bulwark.Contracts;

using StreamJsonRpc;

namespace Bulwark.Ipc;

internal sealed class BulwarkConnection(JsonRpc rpc, NamedPipeClientStream pipe, IUserApi user, IAdminApi? admin) : IBulwarkConnection
{
    public IUserApi User { get; } = user;

    public IAdminApi Admin => admin ?? throw new InvalidOperationException("The Admin API is only available on a connection to the admin pipe.");

    public Task Completion => rpc.Completion;

    public async ValueTask DisposeAsync()
    {
        rpc.Dispose();
        await pipe.DisposeAsync().ConfigureAwait(false);
    }
}
