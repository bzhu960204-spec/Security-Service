using Bulwark.Contracts;
using Bulwark.Core.Compliance;
using Bulwark.Core.Events;
using Bulwark.Service.Compliance;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Service.Tests.Compliance;

public sealed class ComplianceServiceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));
    private readonly StubCheck _check = new("test.check", "测试项");
    private readonly BufferedEventPublisher _events = new();
    private readonly RecordingNotificationPublisher _notifications = new();
    private readonly InMemorySettingsStore _settings = new();
    private readonly FakeFactSource _source;

    public ComplianceServiceTests()
    {
        _source = new FakeFactSource(_time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ComplianceService Create() => new(
        _source,
        [_check],
        _events,
        _notifications,
        _settings,
        new RpcCallContext(),
        _time,
        NullLogger<ComplianceService>.Instance);

    private List<SecurityEvent> DrainEvents()
    {
        var list = new List<SecurityEvent>();
        while (_events.Reader.TryRead(out var e))
        {
            list.Add(e);
        }

        return list;
    }

    [Fact]
    public async Task RunAsync_FirstRun_NoChangeEventsButNotifiesAndKeepsLatest()
    {
        using var service = Create();

        var report = await service.RunAsync("auto", Ct);

        Assert.Empty(DrainEvents());
        Assert.Same(report, service.Latest);
        Assert.Contains(_notifications.Published, n => n.Topic == NotificationTopic.ComplianceChanged);
    }

    [Fact]
    public async Task RunAsync_PassToFail_PublishesWarningEvent()
    {
        using var service = Create();
        await service.RunAsync("auto", Ct);

        _check.Status = ComplianceStatus.Fail;
        await service.RunAsync("auto", Ct);

        var e = Assert.Single(DrainEvents());
        Assert.Equal(EventCategories.Compliance, e.Category);
        Assert.Equal(EventKinds.ComplianceStatusChanged, e.Kind);
        Assert.Equal(EventSeverity.Warning, e.Severity);
        Assert.Equal("test.check", e.Subject);
        Assert.Equal("合规项“测试项”由达标变为不达标", e.Summary);
        Assert.Equal(ComplianceFeatures.Check.Id, e.Feature);
        Assert.False(string.IsNullOrEmpty(e.CorrelationId));
    }

    [Theory]
    [InlineData(ComplianceStatus.Fail, ComplianceStatus.Pass)]
    [InlineData(ComplianceStatus.Pass, ComplianceStatus.Warning)]
    [InlineData(ComplianceStatus.Warning, ComplianceStatus.Fail)]
    public async Task RunAsync_OtherChanges_PublishInfoEvent(ComplianceStatus before, ComplianceStatus after)
    {
        using var service = Create();
        _check.Status = before;
        await service.RunAsync("auto", Ct);

        _check.Status = after;
        await service.RunAsync("auto", Ct);

        Assert.Equal(EventSeverity.Info, Assert.Single(DrainEvents()).Severity);
    }

    [Fact]
    public async Task RunAsync_NoChange_NoEvent()
    {
        using var service = Create();
        await service.RunAsync("auto", Ct);

        await service.RunAsync("auto", Ct);

        Assert.Empty(DrainEvents());
    }

    [Fact]
    public async Task RunAsync_ConcurrentCalls_ShareOneRun()
    {
        using var service = Create();
        _source.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = service.RunAsync("auto", Ct);
        var second = service.RunAsync("user", Ct);
        await Eventually.AssertAsync(() => _source.Calls == 1, "collection started");
        _source.Gate.SetResult();

        Assert.Same(await first, await second);
        Assert.Equal(1, _source.Calls);
    }

    [Fact]
    public async Task Restart_SavedReport_IsReadBackAndUsedForComparison()
    {
        using (var first = Create())
        {
            await first.RunAsync("auto", Ct);
        }

        Assert.NotNull(_settings.GetRaw(ComplianceService.ReportSettingKey));
        using var restarted = Create();
        await restarted.StartAsync(Ct);

        var restored = Assert.IsType<ComplianceReport>(restarted.Latest);
        var item = Assert.Single(restored.Checks);
        Assert.Same(_check, item.Check);
        Assert.Equal(ComplianceStatus.Pass, item.Result.Status);

        _check.Status = ComplianceStatus.Fail;
        await restarted.RunAsync("auto", Ct);
        Assert.Equal(EventSeverity.Warning, Assert.Single(DrainEvents()).Severity);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"collectedAt":"2026-11-30T00:00:00+00:00"}""")]
    [InlineData("""{"collectedAt":"2026-11-30T00:00:00+00:00","overall":"Bogus","checks":[]}""")]
    public async Task Restart_CorruptSavedReport_TreatedAsNone(string json)
    {
        _settings.SetRaw(ComplianceService.ReportSettingKey, json);
        using var service = Create();

        await service.StartAsync(Ct);

        Assert.Null(service.Latest);
    }

    [Fact]
    public void TryBeginOnDemand_WithinThirtySeconds_IsRejected()
    {
        using var service = Create();

        Assert.True(service.TryBeginOnDemand());
        _time.Advance(ComplianceService.OnDemandInterval - TimeSpan.FromSeconds(1));
        Assert.False(service.TryBeginOnDemand());
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(service.TryBeginOnDemand());
    }
}
