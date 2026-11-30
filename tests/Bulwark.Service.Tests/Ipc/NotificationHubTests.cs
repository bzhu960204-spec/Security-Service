using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.Principal;

using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using Nerdbank.Streams;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class NotificationHubTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Publish_SameTopicWithinWindow_SendsOnceWithHighestSeverity()
    {
        var time = new FakeTimeProvider();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance);
        await using var connection = Connection.Create();
        hub.Register(connection.Server);

        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Info });
        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Critical });
        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Warning });
        hub.Publish(new ServerNotification { Topic = NotificationTopic.SafetyChanged });
        time.Advance(NotificationHub.CoalesceWindow - TimeSpan.FromMilliseconds(1));
        await Eventually.SettleAsync();
        Assert.Empty(connection.Received);

        time.Advance(TimeSpan.FromMilliseconds(1));

        await Eventually.AssertAsync(() => connection.Received.Count == 2, "two notifications");
        await Eventually.SettleAsync();
        Assert.Equal(2, connection.Received.Count);
        Assert.Contains(connection.Received, n => n is { Topic: NotificationTopic.EventsAppended, MaxSeverity: EventSeverityLevel.Critical });
        Assert.Contains(connection.Received, n => n is { Topic: NotificationTopic.SafetyChanged, MaxSeverity: null });
    }

    [Fact]
    public async Task Publish_AfterWindow_SendsAgain()
    {
        var time = new FakeTimeProvider();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance);
        await using var connection = Connection.Create();
        hub.Register(connection.Server);

        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);
        await Eventually.AssertAsync(() => connection.Received.Count == 1, "first notification");
        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);

        await Eventually.AssertAsync(() => connection.Received.Count == 2, "second notification");
    }

    [Fact]
    public async Task Publish_SendFails_UnregistersThatConnectionOnly()
    {
        var time = new FakeTimeProvider();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance);
        await using var broken = Connection.Create();
        await using var healthy = Connection.Create();
        hub.Register(broken.Server);
        hub.Register(healthy.Server);
        broken.Server.Dispose();

        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);

        await Eventually.AssertAsync(() => healthy.Received.Count == 1, "healthy connection notified");
        await Eventually.AssertAsync(() => hub.ConnectionCount == 1, "broken connection unregistered");
        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);
        await Eventually.AssertAsync(() => healthy.Received.Count == 2, "healthy connection notified again");
    }

    [Fact]
    public void Publish_NoConnectionsOrNull_DoesNotThrow()
    {
        var time = new FakeTimeProvider();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance);

        hub.Publish(null!); // 故意传入 null：Publish 不得抛出
        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended });
        time.Advance(NotificationHub.CoalesceWindow);
    }

    [Fact]
    public async Task RealPipe_RawClient_ReceivesClientOnServerNotification()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: FixedEnvironmentReader.Use());
        var received = new TaskCompletionSource<ServerNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pipe = new NamedPipeClientStream(
            ".",
            PipeNames.Get(PipeChannel.User, development: true, server.Suffix),
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(3000, Ct);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(pipe, BulwarkJson.CreateFormatter()));
        rpc.AddLocalRpcMethod("client.onServerNotification", new Action<ServerNotification>(n => received.TrySetResult(n)));
        rpc.StartListening();

        // 先完成一次调用，确保服务端已登记该连接
        await rpc.InvokeWithCancellationAsync<CallerInfo>("user.whoAmI", cancellationToken: Ct);
        server.Host.Services.GetRequiredService<INotificationPublisher>()
            .Publish(new ServerNotification { Topic = NotificationTopic.ComplianceChanged });

        var notification = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(NotificationTopic.ComplianceChanged, notification.Topic);
    }

    /// <summary>一对内存中的 JSON-RPC 连接：服务端用于发送，客户端登记 client.onServerNotification。</summary>
    private sealed class Connection : IAsyncDisposable
    {
        private readonly JsonRpc client;

        private Connection(JsonRpc server, JsonRpc client)
        {
            Server = server;
            this.client = client;
        }

        public JsonRpc Server { get; }

        public ConcurrentQueue<ServerNotification> ReceivedQueue { get; } = new();

        public IReadOnlyList<ServerNotification> Received => [.. ReceivedQueue];

        public static Connection Create()
        {
            var (serverStream, clientStream) = FullDuplexStream.CreatePair();
            var server = new JsonRpc(new HeaderDelimitedMessageHandler(serverStream, BulwarkJson.CreateFormatter()));
            var client = new JsonRpc(new HeaderDelimitedMessageHandler(clientStream, BulwarkJson.CreateFormatter()));
            var connection = new Connection(server, client);
            client.AddLocalRpcMethod(NotificationHub.MethodName, new Action<ServerNotification>(connection.ReceivedQueue.Enqueue));
            server.StartListening();
            client.StartListening();
            return connection;
        }

        public ValueTask DisposeAsync()
        {
            client.Dispose();
            Server.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
