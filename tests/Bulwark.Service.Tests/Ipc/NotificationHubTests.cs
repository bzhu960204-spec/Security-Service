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

    // 评审 R1：对端不读取管道时发送永远挂起；不得无限累积未完成的发送，超时后断开
    [Fact]
    public async Task Publish_ClientNotReading_OneSendInFlightThenDisconnectedAfterTimeout()
    {
        var time = new FakeTimeProvider();
        await using var stalled = Connection.Create();
        await using var healthy = Connection.Create();
        var stalledSends = 0;
        var neverCompletes = new TaskCompletionSource();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance, (rpc, notification) =>
        {
            if (rpc == stalled.Server)
            {
                Interlocked.Increment(ref stalledSends);
                return neverCompletes.Task;
            }

            return rpc.NotifyAsync(NotificationHub.MethodName, notification);
        });
        hub.Register(stalled.Server);
        hub.Register(healthy.Server);

        // 8 个窗口共 4 秒，仍在发送超时之内
        for (var i = 1; i <= 8; i++)
        {
            hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Info });
            time.Advance(NotificationHub.CoalesceWindow);
            var expected = i;
            await Eventually.AssertAsync(() => healthy.Received.Count == expected, "healthy connection notified every window");
        }

        Assert.Equal(1, Volatile.Read(ref stalledSends));
        Assert.Equal(2, hub.ConnectionCount);

        time.Advance(NotificationHub.SendTimeout);

        await Eventually.AssertAsync(() => hub.ConnectionCount == 1, "stalled connection unregistered");
        await Eventually.AssertAsync(() => stalled.Server.Completion.IsCompleted, "stalled connection closed");
        Assert.Equal(1, Volatile.Read(ref stalledSends));
        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);
        await Eventually.AssertAsync(() => healthy.Received.Count == 9, "healthy connection still notified");
    }

    [Fact]
    public async Task Publish_WhileSendInFlight_MergesTopicsAndSendsThemAfterCompletion()
    {
        var time = new FakeTimeProvider();
        await using var connection = Connection.Create();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new ConcurrentQueue<ServerNotification>();
        using var hub = new NotificationHub(time, NullLogger<NotificationHub>.Instance, async (_, notification) =>
        {
            sent.Enqueue(notification);
            await gate.Task;
        });
        hub.Register(connection.Server);

        hub.Publish(new ServerNotification { Topic = NotificationTopic.FeaturesChanged });
        time.Advance(NotificationHub.CoalesceWindow);
        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Info });
        time.Advance(NotificationHub.CoalesceWindow);
        hub.Publish(new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Critical });
        time.Advance(NotificationHub.CoalesceWindow);
        await Eventually.SettleAsync();
        Assert.Single(sent);

        gate.SetResult();

        await Eventually.AssertAsync(() => sent.Count == 2, "merged notification sent after the first completed");
        await Eventually.SettleAsync();
        Assert.Equal(2, sent.Count);
        Assert.Contains(sent, n => n is { Topic: NotificationTopic.EventsAppended, MaxSeverity: EventSeverityLevel.Critical });
        Assert.Equal(1, hub.ConnectionCount);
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
        var received = new ConcurrentQueue<ServerNotification>();
        var pipe = new NamedPipeClientStream(
            ".",
            PipeNames.Get(PipeChannel.User, development: true, server.Suffix),
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(3000, Ct);
        using var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(pipe, BulwarkJson.CreateFormatter()));
        rpc.AddLocalRpcMethod("client.onServerNotification", new Action<ServerNotification>(received.Enqueue));
        rpc.StartListening();

        // 先完成一次调用，确保服务端已登记该连接
        await rpc.InvokeWithCancellationAsync<CallerInfo>("user.whoAmI", cancellationToken: Ct);
        server.Host.Services.GetRequiredService<INotificationPublisher>()
            .Publish(new ServerNotification { Topic = NotificationTopic.ComplianceChanged });

        // 启动时写入的事件也可能推送 EventsAppended：只关心本测试发布的主题
        await Eventually.AssertAsync(
            () => received.Any(n => n.Topic == NotificationTopic.ComplianceChanged),
            "ComplianceChanged received");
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
