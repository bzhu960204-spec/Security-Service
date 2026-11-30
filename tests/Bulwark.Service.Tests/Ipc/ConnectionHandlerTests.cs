using System.IO.Pipes;

using Bulwark.Core.Diagnostics;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Tests.Ipc;

public sealed class ConnectionHandlerTests
{
    private static async Task<CapturingLoggerProvider> RunAsync(PipeChannel channel, Func<NamedPipeServerStream, PipeChannel, CallerContext?> readCaller)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var logs = new CapturingLoggerProvider();
        using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        using var services = new ServiceCollection().BuildServiceProvider();
        using var hub = new NotificationHub(TimeProvider.System, factory.CreateLogger<NotificationHub>());
        var handler = new ConnectionHandler(factory.CreateLogger<ConnectionHandler>(), services, new RpcCallContext(), hub, readCaller);

        var pipeName = "bulwark-test-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        var connecting = client.ConnectAsync(timeout.Token);
        await server.WaitForConnectionAsync(timeout.Token);
        await connecting;

        await handler.HandleAsync(server, channel, timeout.Token);

        return logs;
    }

    [Fact]
    public async Task HandleAsync_UnidentifiedCaller_DisconnectsWithAuthAnomaly()
    {
        var logs = await RunAsync(PipeChannel.User, (_, _) => null);

        var entry = Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Equal(LogEventIds.AuthAnomaly, entry.EventId.Id);
        Assert.DoesNotContain(logs.Entries, e => e.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task HandleAsync_NonAdministratorOnAdminPipe_DisconnectsWithAuthAnomaly()
    {
        var logs = await RunAsync(PipeChannel.Admin, (_, channel) => TestCallers.Create(channel));

        var entry = Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Equal(LogEventIds.AuthAnomaly, entry.EventId.Id);
        Assert.Contains(entry.Scope, p => p.Key == "ConnectionId");
        Assert.DoesNotContain(logs.Entries, e => e.Level >= LogLevel.Error);
    }
}
