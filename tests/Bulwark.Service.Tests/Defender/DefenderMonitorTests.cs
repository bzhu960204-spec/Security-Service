using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Events;
using Bulwark.Service.Defender;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Service.Tests.Defender;

public sealed class DefenderMonitorTests
{
    private readonly ScriptedDefenderClient _client = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly RecordingNotificationPublisher _notifications = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero));
    private readonly DefenderMonitor _monitor;

    public DefenderMonitorTests()
    {
        _monitor = new DefenderMonitor(_client, _events, _notifications, _time, NullLogger<DefenderMonitor>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Poll_FirstRunWithExistingThreats_PublishesNothing()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0), ScriptedDefenderClient.Threat(2, 1));

        await _monitor.PollAsync(Ct);

        Assert.Empty(_events.Events);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task Poll_NewThreatId_PublishesOneCriticalEventAndNotifies()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(2, 5), ScriptedDefenderClient.Threat(1, 0));

        await _monitor.PollAsync(Ct);

        var e = Assert.Single(_events.Events);
        Assert.Equal(EventCategories.Defender, e.Category);
        Assert.Equal(EventKinds.DefenderThreatDetected, e.Kind);
        Assert.Equal(EventSeverity.Critical, e.Severity);
        Assert.Equal(EventOutcome.Observed, e.Outcome);
        Assert.Equal(DefenderFeatureIds.Monitor, e.Feature);
        Assert.Equal("Virus:DOS/EICAR_Test_File", e.Subject);
        Assert.Contains("\"threatId\":2", e.DataJson, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(e.CorrelationId));
        Assert.Contains(_notifications.Published, n => n.Topic == NotificationTopic.DefenderChanged);
    }

    [Fact]
    public async Task Poll_ThreatsTemporarilyMissing_DoesNotReportKnownThreatsAgain()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status());
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));

        await _monitor.PollAsync(Ct);

        Assert.Empty(_events.Events);
    }

    [Fact]
    public async Task Poll_SameThreatIdDetectedAgainLater_IsReported()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 30), ScriptedDefenderClient.Threat(1, 0));

        await _monitor.PollAsync(Ct);

        Assert.Equal(EventKinds.DefenderThreatDetected, Assert.Single(_events.Events).Kind);
    }

    [Fact]
    public async Task Poll_RealTimeProtectionTurnedOff_PublishesWarning()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: true));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: false));

        await _monitor.PollAsync(Ct);

        var e = Assert.Single(_events.Events);
        Assert.Equal(EventKinds.DefenderProtectionChanged, e.Kind);
        Assert.Equal(EventSeverity.Warning, e.Severity);
        Assert.Equal("实时保护", e.Subject);
        Assert.Contains("\"field\":\"RealTimeProtectionEnabled\"", e.DataJson, StringComparison.Ordinal);
        Assert.Contains(_notifications.Published, n => n.Topic == NotificationTopic.DefenderChanged);
    }

    [Fact]
    public async Task Poll_TamperAndAntivirusTurnedOff_PublishesOneWarningEach()
    {
        _client.Enqueue(ScriptedDefenderClient.Status());
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(antivirus: false, tamper: false));

        await _monitor.PollAsync(Ct);

        Assert.Equal(["病毒防护", "篡改防护"], _events.Events.Select(e => e.Subject).Order(StringComparer.Ordinal));
        Assert.All(_events.Events, e => Assert.Equal(EventKinds.DefenderProtectionChanged, e.Kind));
    }

    [Fact]
    public async Task Poll_ProtectionTurnedOnOrDefenderUnavailable_PublishesNoWarning()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: false));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: true));
        await _monitor.PollAsync(Ct);
        _client.Enqueue(DefenderStatus.Unavailable("测试"));

        await _monitor.PollAsync(Ct);

        Assert.Empty(_events.Events);
        Assert.Equal(2, _notifications.Published.Count);
    }

    [Fact]
    public async Task Poll_ReadFails_DoesNotThrowAndNextPollWorks()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));
        await _monitor.PollAsync(Ct);
        _client.EnqueueFailure(new InvalidOperationException("WMI failed"));

        await _monitor.PollAsync(Ct);

        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0), ScriptedDefenderClient.Threat(3, 9));
        await _monitor.PollAsync(Ct);
        Assert.Equal(EventKinds.DefenderThreatDetected, Assert.Single(_events.Events).Kind);
    }

    [Fact]
    public async Task Poll_NothingChanged_DoesNotNotify()
    {
        _client.Enqueue(ScriptedDefenderClient.Status(), ScriptedDefenderClient.Threat(1, 0));
        await _monitor.PollAsync(Ct);

        await _monitor.PollAsync(Ct);

        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task RunAsync_PollsEveryMinuteUntilCancelled()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: true));
        _client.Enqueue(ScriptedDefenderClient.Status(realTime: false));

        var running = _monitor.RunAsync(cts.Token);
        await Eventually.SettleAsync();
        Assert.Empty(_events.Events);

        _time.Advance(DefenderMonitor.Interval);
        await Eventually.AssertAsync(() => _events.Events.Count == 1, "second poll after one minute");

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }
}
