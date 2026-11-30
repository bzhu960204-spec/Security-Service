using Bulwark.Contracts;
using Bulwark.Desktop.Notifications;
using Bulwark.Ipc;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Desktop.Tests.Notifications;

public sealed class ToastNotifierTests : IDisposable
{
    private readonly IUserApi _api = Substitute.For<IUserApi>();
    private readonly RecordingDisplay _display = new();
    private readonly IDesktopPreferencesStore _preferences = Substitute.For<IDesktopPreferencesStore>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));
    private readonly ListLogger<ToastNotifier> _logger = new();
    private readonly ToastNotifier _notifier;
    private readonly List<SecurityEventInfo> _events = [];

    public ToastNotifierTests()
    {
        _preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(DesktopPreferences.Default);
        ReturnStoredEvents();
        _notifier = new ToastNotifier(_display, _preferences, _time, _logger);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ServerNotification Appended(EventSeverityLevel severity) =>
        new() { Topic = NotificationTopic.EventsAppended, MaxSeverity = severity };

    public void Dispose() => _notifier.Dispose();

    // 与服务端一致：按 id 倒序，最多 Limit 条
    private void ReturnStoredEvents() =>
        _api.QueryEventsAsync(Arg.Any<EventQueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new EventPage { Items = _events.OrderByDescending(e => e.Id).Take(call.Arg<EventQueryRequest>().Limit).ToList() });

    private void AddEvent(long id, EventSeverityLevel severity = EventSeverityLevel.Warning, string? summary = null) =>
        _events.Add(new SecurityEventInfo
        {
            Id = id,
            OccurredAt = _time.GetUtcNow(),
            Category = "system",
            Kind = "safety.ceiling",
            Severity = severity,
            Outcome = EventOutcomeValue.Observed,
            Summary = summary ?? $"事件 {id}",
        });

    [Fact]
    public async Task HandleConnectedAsync_FirstConnection_RecordsMaxIdWithoutNotifying()
    {
        AddEvent(1);
        AddEvent(2, EventSeverityLevel.Critical);

        await _notifier.HandleConnectedAsync(_api, Ct);

        Assert.Empty(_display.Shown);
        await _api.Received(1).QueryEventsAsync(
            Arg.Is<EventQueryRequest>(r => r.MinSeverity == EventSeverityLevel.Warning && r.Limit == 20 && r.BeforeId == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleNotificationAsync_AfterFirstConnection_NotifiesOnlyNewEvents()
    {
        AddEvent(1);
        await _notifier.HandleConnectedAsync(_api, Ct);
        AddEvent(2);

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);
        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);

        var shown = Assert.Single(_display.Shown);
        Assert.Equal(new Shown(ToastNotifier.WarningTitle, "事件 2", false), shown);
    }

    [Fact]
    public async Task HandleConnectedAsync_Reconnected_NotifiesEventsFromWhileDisconnected()
    {
        AddEvent(1);
        await _notifier.HandleConnectedAsync(_api, Ct);
        AddEvent(2, EventSeverityLevel.Critical, "安全上限配置无效");

        await _notifier.HandleConnectedAsync(_api, Ct);

        Assert.Equal([new Shown(ToastNotifier.CriticalTitle, "安全上限配置无效", true)], _display.Shown);
    }

    [Fact]
    public async Task HandleNotificationAsync_InfoMaxSeverity_DoesNotQueryOrNotify()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        _api.ClearReceivedCalls();
        AddEvent(5);

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Info), _api, Ct);
        await _notifier.HandleNotificationAsync(new ServerNotification { Topic = NotificationTopic.SafetyChanged }, _api, Ct);

        Assert.Empty(_display.Shown);
        await _api.DidNotReceive().QueryEventsAsync(Arg.Any<EventQueryRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleNotificationAsync_InfoEventsInResult_AreNotNotified()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        AddEvent(1, EventSeverityLevel.Info);
        AddEvent(2, EventSeverityLevel.Warning);

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);

        Assert.Equal(["事件 2"], _display.Shown.Select(s => s.Text));
    }

    [Fact]
    public async Task HandleNotificationAsync_MoreThanThreeInAMinute_MergesTheRest()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        for (var id = 1; id <= 5; id++)
        {
            AddEvent(id);
        }

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);

        Assert.Equal(["事件 1", "事件 2", "还有 3 条新的安全事件"], _display.Shown.Select(s => s.Text));
    }

    [Fact]
    public async Task HandleNotificationAsync_LimitReached_DefersMergedNotificationUntilTheMinutePasses()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        for (var id = 1; id <= 3; id++)
        {
            AddEvent(id);
        }

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);
        _time.Advance(TimeSpan.FromSeconds(10));
        AddEvent(4);
        AddEvent(5, EventSeverityLevel.Critical);
        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Critical), _api, Ct);

        Assert.Equal(3, _display.Shown.Count);

        _time.Advance(TimeSpan.FromSeconds(50));
        await _notifier.BackgroundWork;

        Assert.Equal(4, _display.Shown.Count);
        Assert.Equal(new Shown(ToastNotifier.CriticalTitle, "还有 2 条新的安全事件", true), _display.Shown[^1]);
    }

    [Fact]
    public async Task HandleNotificationAsync_NotificationsDisabled_DoesNotNotifyAndDoesNotReplayLater()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        _preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(new DesktopPreferences { NotificationsEnabled = false });
        AddEvent(1);

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);
        _preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(DesktopPreferences.Default);
        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);

        Assert.Empty(_display.Shown);
    }

    [Fact]
    public async Task HandleNotificationAsync_LongSummary_IsTruncatedTo200Characters()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        AddEvent(1, summary: new string('长', 300));

        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);

        var text = Assert.Single(_display.Shown).Text;
        Assert.Equal(200, text.Length);
        Assert.EndsWith("…", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleNotificationAsync_QueryFails_ExceptionPropagatesAndStateIsUnchanged()
    {
        await _notifier.HandleConnectedAsync(_api, Ct);
        _api.QueryEventsAsync(Arg.Any<EventQueryRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务"));

        await Assert.ThrowsAsync<BulwarkRpcException>(() => _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct));

        ReturnStoredEvents();
        AddEvent(1);
        await _notifier.HandleNotificationAsync(Appended(EventSeverityLevel.Warning), _api, Ct);
        Assert.Single(_display.Shown);
    }

    private sealed record Shown(string Title, string Text, bool Critical);

    private sealed class RecordingDisplay : INotificationDisplay
    {
        public List<Shown> Shown { get; } = [];

        public void Show(string title, string text, bool critical) => Shown.Add(new Shown(title, text, critical));
    }
}
