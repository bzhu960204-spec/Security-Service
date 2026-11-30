using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

using StreamJsonRpc;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 服务端推送（ADR-0009 §4）：登记每个已建立的连接；同一主题在 500 毫秒内合并为一次
/// （EventsAppended 取最高严重级别），然后对每个连接发送 JSON-RPC 通知。
/// 每个连接同一时间最多一个未完成的发送，期间的新主题合并进该连接的待发集合；
/// 发送失败或超过 5 秒未完成（对端不读取管道）时注销并关闭该连接。
/// </summary>
internal sealed partial class NotificationHub : INotificationPublisher, IDisposable
{
    internal static readonly TimeSpan CoalesceWindow = TimeSpan.FromMilliseconds(500);
    internal static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    internal static readonly string MethodName =
        RpcMethodNames.Transform(RpcMethodNames.ClientPrefix)(nameof(IClientCallbacks.OnServerNotificationAsync));

    private readonly TimeProvider _time;
    private readonly ILogger<NotificationHub> _logger;
    private readonly Func<JsonRpc, ServerNotification, Task> _send;
    private readonly Lock _sync = new();
    private readonly Dictionary<JsonRpc, ConnectionState> _connections = [];
    private readonly Dictionary<NotificationTopic, EventSeverityLevel?> _pending = [];
    private readonly ITimer _timer;
    private bool _armed;

    public NotificationHub(TimeProvider timeProvider, ILogger<NotificationHub> logger)
        : this(timeProvider, logger, static (rpc, notification) => rpc.NotifyAsync(MethodName, notification))
    {
    }

    // 测试用：替换实际的发送
    internal NotificationHub(TimeProvider timeProvider, ILogger<NotificationHub> logger, Func<JsonRpc, ServerNotification, Task> send)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(send);
        _time = timeProvider;
        _logger = logger;
        _send = send;
        _timer = timeProvider.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Register(JsonRpc rpc)
    {
        ArgumentNullException.ThrowIfNull(rpc);
        lock (_sync)
        {
            _connections.TryAdd(rpc, new ConnectionState());
        }
    }

    public void Unregister(JsonRpc rpc)
    {
        ArgumentNullException.ThrowIfNull(rpc);
        lock (_sync)
        {
            _connections.Remove(rpc);
        }
    }

    internal int ConnectionCount
    {
        get
        {
            lock (_sync)
            {
                return _connections.Count;
            }
        }
    }

    public void Publish(ServerNotification notification)
    {
        if (notification is null)
        {
            return;
        }

        lock (_sync)
        {
            Merge(_pending, notification.Topic, notification.MaxSeverity);

            if (!_armed)
            {
                _armed = true;
                _timer.Change(CoalesceWindow, Timeout.InfiniteTimeSpan);
            }
        }
    }

    public void Dispose() => _timer.Dispose();

    private static void Merge(Dictionary<NotificationTopic, EventSeverityLevel?> pending, NotificationTopic topic, EventSeverityLevel? severity) =>
        pending[topic] = pending.TryGetValue(topic, out var existing) ? Max(existing, severity) : severity;

    private static EventSeverityLevel? Max(EventSeverityLevel? a, EventSeverityLevel? b) =>
        a is null ? b : b is null ? a : (EventSeverityLevel)Math.Max((int)a.Value, (int)b.Value);

    private void Flush()
    {
        List<JsonRpc> toStart = [];
        lock (_sync)
        {
            _armed = false;
            foreach (var (rpc, state) in _connections)
            {
                foreach (var (topic, severity) in _pending)
                {
                    Merge(state.Pending, topic, severity);
                }

                // 上一次发送还没完成：新主题留在该连接的待发集合中，由正在进行的发送循环带走
                if (!state.Sending && state.Pending.Count > 0)
                {
                    state.Sending = true;
                    toStart.Add(rpc);
                }
            }

            _pending.Clear();
        }

        foreach (var rpc in toStart)
        {
            _ = SendPendingAsync(rpc);
        }
    }

    // 推送是 ADR-0006 §4 的“发出去不管”的后台任务：所有异常都在这里处理
    private async Task SendPendingAsync(JsonRpc rpc)
    {
        while (true)
        {
            List<ServerNotification> batch;
            lock (_sync)
            {
                if (!_connections.TryGetValue(rpc, out var state))
                {
                    return;
                }

                if (state.Pending.Count == 0)
                {
                    state.Sending = false;
                    return;
                }

                batch = [.. state.Pending.Select(p => new ServerNotification { Topic = p.Key, MaxSeverity = p.Value })];
                state.Pending.Clear();
            }

            foreach (var notification in batch)
            {
                try
                {
                    await _send(rpc, notification).WaitAsync(SendTimeout, _time).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    LogSendTimedOut(notification.Topic, SendTimeout.TotalSeconds);
                    Drop(rpc);
                    return;
                }
                catch (Exception ex)
                {
                    // 推送只是提示：发送失败的连接不再推送，不影响其他连接和发布者
                    LogSendFailed(ex, notification.Topic);
                    Drop(rpc);
                    return;
                }
            }
        }
    }

    // 注销并关闭连接：ConnectionHandler 随之结束，客户端会重连并重新查询
    private void Drop(JsonRpc rpc)
    {
        Unregister(rpc);
        try
        {
            rpc.Dispose();
        }
        catch (Exception ex)
        {
            LogDisposeFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Sending notification {Topic} failed; the connection is no longer notified")]
    private partial void LogSendFailed(Exception exception, NotificationTopic topic);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending notification {Topic} did not complete within {Seconds} seconds; the client is not reading and is disconnected")]
    private partial void LogSendTimedOut(NotificationTopic topic, double seconds);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Closing a connection after a failed notification threw")]
    private partial void LogDisposeFailed(Exception exception);

    private sealed class ConnectionState
    {
        public Dictionary<NotificationTopic, EventSeverityLevel?> Pending { get; } = [];

        public bool Sending { get; set; }
    }
}
