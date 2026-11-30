using System.Collections.Concurrent;

using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Tests.Ipc;

/// <summary>BulwarkClientOptions.Callbacks：客户端接收服务端推送（ADR-0009 §4）。</summary>
public sealed class ClientCallbacksTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connect_WithCallbacks_ReceivesPublishedNotification()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: FixedEnvironmentReader.Use());
        var callbacks = new RecordingCallbacks();
        await using var connection = await BulwarkClient.ConnectAsync(server.ClientOptions() with { Callbacks = callbacks }, Ct);

        // 先完成一次调用，确保服务端已登记该连接
        await connection.User.WhoAmIAsync(Ct);
        Publish(server, new ServerNotification { Topic = NotificationTopic.FeaturesChanged });

        // 启动时写入的事件也可能推送 EventsAppended：只关心本测试发布的主题
        await Eventually.AssertAsync(
            () => callbacks.Received.Any(n => n is { Topic: NotificationTopic.FeaturesChanged, MaxSeverity: null }),
            "FeaturesChanged received by the client callback");
    }

    [Fact]
    public async Task Connect_WithoutCallbacks_ServerSendDoesNotBreakTheConnection()
    {
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: FixedEnvironmentReader.Use());
        var callbacks = new RecordingCallbacks();
        await using var silent = await BulwarkClient.ConnectAsync(server.ClientOptions(), Ct);
        await using var listening = await BulwarkClient.ConnectAsync(server.ClientOptions() with { Callbacks = callbacks }, Ct);
        await silent.User.WhoAmIAsync(Ct);
        await listening.User.WhoAmIAsync(Ct);
        var hub = server.Host.Services.GetRequiredService<NotificationHub>();
        Assert.Equal(2, hub.ConnectionCount);

        Publish(server, new ServerNotification { Topic = NotificationTopic.ComplianceChanged });

        // 另一个连接收到，说明推送已经发出
        await Eventually.AssertAsync(
            () => callbacks.Received.Any(n => n.Topic == NotificationTopic.ComplianceChanged),
            "ComplianceChanged received by the listening client");
        await Eventually.SettleAsync();
        Assert.False(silent.Completion.IsCompleted);
        Assert.Equal(2, hub.ConnectionCount);
        var caller = await silent.User.WhoAmIAsync(Ct);
        Assert.Equal("User", caller.Channel);
    }

    private static void Publish(IpcTestServer server, ServerNotification notification) =>
        server.Host.Services.GetRequiredService<INotificationPublisher>().Publish(notification);

    private sealed class RecordingCallbacks : IClientCallbacks
    {
        private readonly ConcurrentQueue<ServerNotification> _received = new();

        public IReadOnlyList<ServerNotification> Received => [.. _received];

        public Task OnServerNotificationAsync(ServerNotification notification)
        {
            _received.Enqueue(notification);
            return Task.CompletedTask;
        }
    }
}
