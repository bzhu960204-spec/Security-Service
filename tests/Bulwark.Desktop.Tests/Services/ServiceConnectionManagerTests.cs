using System.Text.Json;
using System.Threading.Channels;

using Bulwark.Contracts;
using Bulwark.Desktop.Bridge;
using Bulwark.Desktop.Services;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

using NSubstitute;

namespace Bulwark.Desktop.Tests.Services;

public sealed class ServiceConnectionManagerTests
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);

    private static BulwarkRpcException Unavailable() =>
        new(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务，请确认服务正在运行。");

    private static async Task<ConnectionChangedEventArgs> NextEventAsync(ChannelReader<ConnectionChangedEventArgs> events)
    {
        using var timeout = new CancellationTokenSource(EventTimeout);
        return await events.ReadAsync(timeout.Token);
    }

    private static async Task AdvanceNextAsync(RecordingTimeProvider time, TimeSpan expected)
    {
        var due = await time.NextDueTimeAsync();
        Assert.Equal(expected, due);
        time.Advance(due);
    }

    /// <summary>按脚本依次执行每次连接；脚本用完后一律失败。</summary>
    private sealed class Harness : IAsyncDisposable
    {
        private readonly Queue<Func<Task<IBulwarkConnection>>> _script;
        private readonly Channel<ConnectionChangedEventArgs> _events = Channel.CreateUnbounded<ConnectionChangedEventArgs>();
        private int _connectCount;

        public Harness(params Func<Task<IBulwarkConnection>>[] script)
        {
            _script = new Queue<Func<Task<IBulwarkConnection>>>(script);
            Time = new RecordingTimeProvider();
            Logger = new ListLogger<ServiceConnectionManager>();
            Manager = new ServiceConnectionManager(new BulwarkClientOptions { Channel = PipeChannel.User }, Time, Logger, ConnectAsync);
            Manager.ConnectionChanged += (_, args) => _events.Writer.TryWrite(args);
        }

        public RecordingTimeProvider Time { get; }

        public ListLogger<ServiceConnectionManager> Logger { get; }

        public ServiceConnectionManager Manager { get; }

        public ChannelReader<ConnectionChangedEventArgs> Events => _events.Reader;

        public int ConnectCount => Volatile.Read(ref _connectCount);

        public BulwarkClientOptions? LastOptions { get; private set; }

        public ValueTask DisposeAsync() => Manager.DisposeAsync();

        private Task<IBulwarkConnection> ConnectAsync(BulwarkClientOptions options, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _connectCount);
            LastOptions = options;
            Func<Task<IBulwarkConnection>> step;
            lock (_script)
            {
                step = _script.Count > 0 ? _script.Dequeue() : () => throw Unavailable();
            }

            return step();
        }
    }

    private static Func<Task<IBulwarkConnection>> Succeed(FakeConnection connection) =>
        () => Task.FromResult<IBulwarkConnection>(connection);

    private static Func<Task<IBulwarkConnection>> Fail() => () => throw Unavailable();

    [Fact]
    public async Task Start_ConnectKeepsFailing_RetriesAfter1_2_5_10_Then10SecondsEach()
    {
        await using var harness = new Harness();
        harness.Manager.Start();

        foreach (var seconds in new[] { 1, 2, 5, 10, 10, 10 })
        {
            await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(seconds));
        }

        Assert.True(harness.ConnectCount >= 6);
        Assert.False(harness.Manager.IsConnected);
        Assert.Null(harness.Manager.CurrentUserApi);
    }

    [Fact]
    public async Task Start_ServiceReachable_ReportsConnectedAndExposesUserApi()
    {
        var connection = new FakeConnection();
        await using var harness = new Harness(Succeed(connection));

        harness.Manager.Start();
        var args = await NextEventAsync(harness.Events);

        Assert.True(args.Connected);
        Assert.Null(args.Reason);
        Assert.True(harness.Manager.IsConnected);
        Assert.Same(connection.UserApi, harness.Manager.CurrentUserApi);
        Assert.Null(harness.Manager.DisconnectReason);
    }

    [Fact]
    public async Task Start_FirstAttemptFails_ReportsDisconnectedWithReasonOnce()
    {
        await using var harness = new Harness();

        harness.Manager.Start();
        var args = await NextEventAsync(harness.Events);
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(2));

        Assert.False(args.Connected);
        Assert.Equal("无法连接壁垒服务，请确认服务正在运行", args.Reason);
        Assert.Equal(args.Reason, harness.Manager.DisconnectReason);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(harness.Events.TryRead(out _));
    }

    [Fact]
    public async Task Connection_DropsAfterEarlierFailures_RestartsScheduleFromOneSecond()
    {
        var connection = new FakeConnection();
        await using var harness = new Harness(Fail(), Fail(), Succeed(connection));
        harness.Manager.Start();
        Assert.False((await NextEventAsync(harness.Events)).Connected);
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(2));
        Assert.True((await NextEventAsync(harness.Events)).Connected);

        connection.Drop();
        var dropped = await NextEventAsync(harness.Events);

        Assert.False(dropped.Connected);
        Assert.Equal("与壁垒服务的连接已断开", dropped.Reason);
        Assert.False(harness.Manager.IsConnected);
        Assert.Equal(1, connection.DisposeCount);

        // 成功连接过之后，间隔从头开始，而不是接着之前的 5 秒
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Connection_DropsAndServiceReturns_ReconnectsAndReportsConnectedAgain()
    {
        var first = new FakeConnection();
        var second = new FakeConnection();
        await using var harness = new Harness(Succeed(first), Succeed(second));
        harness.Manager.Start();
        Assert.True((await NextEventAsync(harness.Events)).Connected);

        first.Drop();
        Assert.False((await NextEventAsync(harness.Events)).Connected);
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));
        var reconnected = await NextEventAsync(harness.Events);

        Assert.True(reconnected.Connected);
        Assert.Same(second.UserApi, harness.Manager.CurrentUserApi);
    }

    [Fact]
    public async Task Start_ApiVersionMismatch_DisconnectsLogsErrorAndRetries()
    {
        var connection = new FakeConnection(apiVersion: ApiInfo.Version + 1);
        await using var harness = new Harness(Succeed(connection));

        harness.Manager.Start();
        var args = await NextEventAsync(harness.Events);
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));

        Assert.False(args.Connected);
        Assert.Equal("版本不一致", args.Reason);
        Assert.False(harness.Manager.IsConnected);
        Assert.Null(harness.Manager.CurrentUserApi);
        Assert.Equal(1, connection.DisposeCount);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Error);
        Assert.True(harness.ConnectCount >= 1);
    }

    [Fact]
    public async Task Start_ServerIdentityRejected_ReportsForgedServiceAndLogsCriticalOncePerCycle()
    {
        static Func<Task<IBulwarkConnection>> Forged() => () => throw new ServerIdentityException("image path mismatch");
        await using var harness = new Harness(Forged(), Forged());

        harness.Manager.Start();
        var args = await NextEventAsync(harness.Events);
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(1));
        await AdvanceNextAsync(harness.Time, TimeSpan.FromSeconds(2));

        Assert.False(args.Connected);
        Assert.Equal("检测到伪造的壁垒服务", args.Reason);
        Assert.Equal(2, harness.Logger.Entries.Count(e => e.Level == LogLevel.Critical));
        Assert.False(harness.Manager.IsConnected);
    }

    [Fact]
    public async Task DisposeAsync_WhileWaitingToRetry_StopsConnecting()
    {
        var harness = new Harness();
        harness.Manager.Start();
        var due = await harness.Time.NextDueTimeAsync();

        await harness.DisposeAsync();
        var countAfterDispose = harness.ConnectCount;
        harness.Time.Advance(due + TimeSpan.FromSeconds(30));
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(countAfterDispose, harness.ConnectCount);
    }

    [Fact]
    public async Task DisposeAsync_WhileConnected_DisposesTheConnection()
    {
        var connection = new FakeConnection();
        var harness = new Harness(Succeed(connection));
        harness.Manager.Start();
        Assert.True((await NextEventAsync(harness.Events)).Connected);

        await harness.DisposeAsync();

        Assert.Equal(1, connection.DisposeCount);
        Assert.False(harness.Manager.IsConnected);
    }

    [Fact]
    public void Constructor_AdminChannel_Throws()
    {
        var options = new BulwarkClientOptions { Channel = PipeChannel.Admin };

        Assert.Throws<ArgumentException>(
            () => new ServiceConnectionManager(options, TimeProvider.System, new ListLogger<ServiceConnectionManager>()));
    }

    [Fact]
    public async Task Start_CalledTwice_Throws()
    {
        await using var harness = new Harness();
        harness.Manager.Start();

        Assert.Throws<InvalidOperationException>(harness.Manager.Start);
    }

    [Fact]
    public async Task Connect_PassesCallbacksThatRaiseServerNotificationReceivedAndForwardToBridgeEvent()
    {
        var connection = new FakeConnection();
        await using var harness = new Harness(Succeed(connection));
        var received = new List<ServerNotificationEventArgs>();
        harness.Manager.ServerNotificationReceived += (_, args) => received.Add(args);
        harness.Manager.Start();
        Assert.True((await NextEventAsync(harness.Events)).Connected);

        var callbacks = harness.LastOptions?.Callbacks;
        Assert.NotNull(callbacks);
        Assert.Equal(PipeChannel.User, harness.LastOptions?.Channel);
        await callbacks.OnServerNotificationAsync(
            new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Critical });

        var args = Assert.Single(received);
        var dispatcher = new BridgeDispatcher(new BridgeOptions("https://bulwark-ui.example"), Substitute.For<IBridgeBackend>(), new ListLogger<BridgeDispatcher>());
        using var json = JsonDocument.Parse(dispatcher.CreateServerNotificationEvent(args.Notification));
        Assert.Equal("event", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("server.notification", json.RootElement.GetProperty("name").GetString());
        Assert.Equal("EventsAppended", json.RootElement.GetProperty("payload").GetProperty("topic").GetString());
        Assert.Equal("Critical", json.RootElement.GetProperty("payload").GetProperty("maxSeverity").GetString());
    }
}
