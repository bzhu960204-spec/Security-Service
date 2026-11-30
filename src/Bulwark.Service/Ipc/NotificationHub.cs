using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

using StreamJsonRpc;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 服务端推送（ADR-0009 §4）：登记每个已建立的连接；同一主题在 500 毫秒内合并为一次
/// （EventsAppended 取最高严重级别），然后对每个连接发送 JSON-RPC 通知。发送失败只记录 Debug 并注销该连接。
/// </summary>
internal sealed partial class NotificationHub : INotificationPublisher, IDisposable
{
    internal static readonly TimeSpan CoalesceWindow = TimeSpan.FromMilliseconds(500);

    internal static readonly string MethodName =
        RpcMethodNames.Transform(RpcMethodNames.ClientPrefix)(nameof(IClientCallbacks.OnServerNotificationAsync));

    private readonly ILogger<NotificationHub> _logger;
    private readonly Lock _sync = new();
    private readonly HashSet<JsonRpc> _connections = [];
    private readonly Dictionary<NotificationTopic, EventSeverityLevel?> _pending = [];
    private readonly ITimer _timer;
    private bool _armed;

    public NotificationHub(TimeProvider timeProvider, ILogger<NotificationHub> logger)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _logger = logger;
        _timer = timeProvider.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Register(JsonRpc rpc)
    {
        ArgumentNullException.ThrowIfNull(rpc);
        lock (_sync)
        {
            _connections.Add(rpc);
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
            _pending[notification.Topic] = _pending.TryGetValue(notification.Topic, out var existing)
                ? Max(existing, notification.MaxSeverity)
                : notification.MaxSeverity;

            if (!_armed)
            {
                _armed = true;
                _timer.Change(CoalesceWindow, Timeout.InfiniteTimeSpan);
            }
        }
    }

    public void Dispose() => _timer.Dispose();

    private static EventSeverityLevel? Max(EventSeverityLevel? a, EventSeverityLevel? b) =>
        a is null ? b : b is null ? a : (EventSeverityLevel)Math.Max((int)a.Value, (int)b.Value);

    private void Flush()
    {
        List<ServerNotification> notifications;
        List<JsonRpc> connections;
        lock (_sync)
        {
            _armed = false;
            notifications = [.. _pending.Select(p => new ServerNotification { Topic = p.Key, MaxSeverity = p.Value })];
            _pending.Clear();
            connections = [.. _connections];
        }

        foreach (var connection in connections)
        {
            foreach (var notification in notifications)
            {
                _ = SendAsync(connection, notification);
            }
        }
    }

    private async Task SendAsync(JsonRpc connection, ServerNotification notification)
    {
        try
        {
            await connection.NotifyAsync(MethodName, notification).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 推送只是提示：发送失败的连接不再推送，不影响其他连接和发布者
            LogSendFailed(ex, notification.Topic);
            Unregister(connection);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Sending notification {Topic} failed; the connection is no longer notified")]
    private partial void LogSendFailed(Exception exception, NotificationTopic topic);
}
