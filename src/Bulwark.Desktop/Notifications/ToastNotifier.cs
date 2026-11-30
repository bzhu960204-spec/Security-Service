using Bulwark.Contracts;
using Bulwark.Desktop.Services;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Notifications;

/// <summary>
/// 把服务端的 EventsAppended 推送变为系统通知（T1.13）。推送只是提示，收到后重新查询（ADR-0009 §4）：
/// 只通知 Id 大于“上次已通知的最大 Id”的 Warning 及以上事件；第一次连接只记录当前最大 Id；
/// 之后每次重新连接立即检查一次，补上断线期间的事件；每分钟最多 3 条，超出的合并为一条。
/// </summary>
internal sealed partial class ToastNotifier : IDisposable
{
    internal const int MaxPerMinute = 3;
    internal const int QueryLimit = 20;
    internal const int MaxTextLength = 200;
    internal const string CriticalTitle = "壁垒：重要安全事件";
    internal const string WarningTitle = "壁垒";

    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);

    private readonly INotificationDisplay _display;
    private readonly IDesktopPreferencesStore _preferences;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ToastNotifier> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Queue<DateTimeOffset> _shownAt = new();

    // 以下字段只在持有 _gate 时访问
    private long? _lastNotifiedId;
    private int _pendingCount;
    private bool _pendingCritical;
    private ITimer? _flushTimer;
    private bool _disposed;

    public ToastNotifier(
        INotificationDisplay display,
        IDesktopPreferencesStore preferences,
        TimeProvider timeProvider,
        ILogger<ToastNotifier> logger)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _display = display;
        _preferences = preferences;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>最近一次后台处理（事件处理函数、合并定时器）的任务；供测试等待。</summary>
    internal Task BackgroundWork { get; private set; } = Task.CompletedTask;

    /// <summary>订阅连接管理器的事件。处理函数在后台线程上触发，只启动异步处理，不阻塞。</summary>
    public void Attach(ServiceConnectionManager connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        connection.ConnectionChanged += (_, e) =>
        {
            if (e.Connected && connection.CurrentUserApi is { } api)
            {
                RunInBackground(() => HandleConnectedAsync(api, CancellationToken.None));
            }
        };
        connection.ServerNotificationReceived += (_, e) =>
        {
            if (connection.CurrentUserApi is { } api)
            {
                RunInBackground(() => HandleNotificationAsync(e.Notification, api, CancellationToken.None));
            }
        };
    }

    /// <summary>已连接（首次或重新连接）。</summary>
    public async Task HandleConnectedAsync(IUserApi api, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(api);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            await CheckLockedAsync(api, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task HandleNotificationAsync(ServerNotification notification, IUserApi api, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(api);
        if (notification.Topic != NotificationTopic.EventsAppended
            || notification.MaxSeverity is not { } severity
            || severity < EventSeverityLevel.Warning)
        {
            return;
        }

        await HandleConnectedAsync(api, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        // 不释放 _gate：后台处理可能仍在等待它；SemaphoreSlim 未使用 AvailableWaitHandle 时无需释放
        if (!_gate.Wait(0))
        {
            _disposed = true;
            return;
        }

        try
        {
            _disposed = true;
            _flushTimer?.Dispose();
            _flushTimer = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task CheckLockedAsync(IUserApi api, CancellationToken cancellationToken)
    {
        var page = await api.QueryEventsAsync(
            new EventQueryRequest { MinSeverity = EventSeverityLevel.Warning, Limit = QueryLimit },
            cancellationToken).ConfigureAwait(false);

        // 第一次连接：只记录当前最大 Id，不弹出历史事件
        if (_lastNotifiedId is not { } lastId)
        {
            _lastNotifiedId = page.Items.Count == 0 ? 0 : page.Items.Max(e => e.Id);
            return;
        }

        var fresh = page.Items
            .Where(e => e.Id > lastId && e.Severity >= EventSeverityLevel.Warning)
            .OrderBy(e => e.Id)
            .ToList();
        if (fresh.Count == 0)
        {
            return;
        }

        _lastNotifiedId = fresh[^1].Id;

        var preferences = await _preferences.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!preferences.NotificationsEnabled)
        {
            // 关闭通知期间的事件不再补弹
            ClearPending();
            return;
        }

        Deliver(fresh);
    }

    private void Deliver(List<SecurityEventInfo> fresh)
    {
        var slots = AvailableSlots();
        if (slots == 0)
        {
            _pendingCount += fresh.Count;
            _pendingCritical |= fresh.Exists(IsCritical);
            ScheduleFlush();
            return;
        }

        // 能全部单独显示就单独显示；否则留出最后一个名额给合并通知
        var individual = _pendingCount == 0 && fresh.Count <= slots ? fresh.Count : Math.Min(fresh.Count, slots - 1);
        foreach (var item in fresh.Take(individual))
        {
            Show(IsCritical(item) ? CriticalTitle : WarningTitle, Truncate(item.Summary), IsCritical(item));
        }

        var rest = fresh.Skip(individual).ToList();
        var restCount = _pendingCount + rest.Count;
        var restCritical = _pendingCritical || rest.Exists(IsCritical);
        ClearPending();
        if (restCount > 0)
        {
            ShowMerged(restCount, restCritical);
        }
    }

    private async Task FlushAsync()
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            _flushTimer?.Dispose();
            _flushTimer = null;
            if (_disposed || _pendingCount == 0)
            {
                return;
            }

            var preferences = await _preferences.GetAsync(CancellationToken.None).ConfigureAwait(false);
            if (!preferences.NotificationsEnabled)
            {
                ClearPending();
                return;
            }

            if (AvailableSlots() == 0)
            {
                ScheduleFlush();
                return;
            }

            var count = _pendingCount;
            var critical = _pendingCritical;
            ClearPending();
            ShowMerged(count, critical);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ScheduleFlush()
    {
        if (_flushTimer is not null || _shownAt.Count == 0)
        {
            return;
        }

        var due = _shownAt.Peek() + RateWindow - _timeProvider.GetUtcNow();
        if (due < TimeSpan.Zero)
        {
            due = TimeSpan.Zero;
        }

        _flushTimer = _timeProvider.CreateTimer(_ => RunInBackground(FlushAsync), null, due, Timeout.InfiniteTimeSpan);
    }

    private int AvailableSlots()
    {
        var now = _timeProvider.GetUtcNow();
        while (_shownAt.Count > 0 && now - _shownAt.Peek() >= RateWindow)
        {
            _shownAt.Dequeue();
        }

        return Math.Max(0, MaxPerMinute - _shownAt.Count);
    }

    private void ShowMerged(int count, bool critical) =>
        Show(critical ? CriticalTitle : WarningTitle, $"还有 {count} 条新的安全事件", critical);

    private void Show(string title, string text, bool critical)
    {
        _shownAt.Enqueue(_timeProvider.GetUtcNow());
        _display.Show(title, text, critical);
    }

    private void ClearPending()
    {
        _pendingCount = 0;
        _pendingCritical = false;
    }

    private static bool IsCritical(SecurityEventInfo item) => item.Severity == EventSeverityLevel.Critical;

    internal static string Truncate(string summary)
    {
        if (summary.Length <= MaxTextLength)
        {
            return summary;
        }

        var length = MaxTextLength - 1;
        if (char.IsHighSurrogate(summary[length - 1]))
        {
            length--;
        }

        return string.Concat(summary.AsSpan(0, length), "…");
    }

    private void RunInBackground(Func<Task> work) => BackgroundWork = RunGuardedAsync(work);

    // ADR-0006：后台事件处理的边界，任何异常都只记录日志
    private async Task RunGuardedAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogNotifyFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to check for new security events to notify")]
    private partial void LogNotifyFailed(Exception exception);
}
