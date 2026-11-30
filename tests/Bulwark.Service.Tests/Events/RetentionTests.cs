using Bulwark.Core.Events;
using Bulwark.Core.Retention;
using Bulwark.Core.Settings;
using Bulwark.Service.Events;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Service.Tests.Events;

public sealed class RetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EventRetentionTask_Defaults_PrunesAuditSeparatelyAndKeepsAuditOutOfMaxRows()
    {
        var store = Substitute.For<IEventStore>();
        var task = new EventRetentionTask(store, Substitute.For<ISettingsStore>(), NullLogger<EventRetentionTask>.Instance);

        await task.PruneAsync(Now, Ct);

        await store.Received(1).PruneCategoryAsync(EventCategories.Audit, Now.AddDays(-365), Arg.Any<CancellationToken>());
        await store.Received(1).PruneAsync(
            Now.AddDays(-90),
            1_000_000,
            Arg.Is<IReadOnlyCollection<string>>(c => c.SequenceEqual(new[] { EventCategories.Audit })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EventRetentionTask_ConfiguredValues_AreUsed_InvalidValuesFallBackToDefaults()
    {
        var store = Substitute.For<IEventStore>();
        var settings = Substitute.For<ISettingsStore>();
        settings.GetAsync<long?>(EventRetentionTask.RetentionDaysKey, Arg.Any<CancellationToken>()).Returns(30L);
        settings.GetAsync<long?>(EventRetentionTask.AuditRetentionDaysKey, Arg.Any<CancellationToken>()).Returns(0L);
        settings.GetAsync<long?>(EventRetentionTask.MaxRowsKey, Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk"));
        var task = new EventRetentionTask(store, settings, NullLogger<EventRetentionTask>.Instance);

        await task.PruneAsync(Now, Ct);

        await store.Received(1).PruneCategoryAsync(EventCategories.Audit, Now.AddDays(-365), Arg.Any<CancellationToken>());
        await store.Received(1).PruneAsync(Now.AddDays(-30), 1_000_000, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RetentionService_OneTaskFails_OthersStillRunAfterInitialDelay()
    {
        var time = new FakeTimeProvider(Now);
        var failing = Substitute.For<IRetentionTask>();
        failing.Name.Returns("failing");
        failing.PruneAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk"));
        var healthy = Substitute.For<IRetentionTask>();
        healthy.Name.Returns("healthy");
        using var service = new RetentionService([failing, healthy], time, NullLogger<RetentionService>.Instance);
        await service.StartAsync(Ct);
        try
        {
            // .NET 10 的 BackgroundService 在线程池上运行 ExecuteAsync：先让它创建好首次延迟的计时器再推进时间
            await Eventually.SettleAsync();
            time.Advance(RetentionService.InitialDelay - TimeSpan.FromSeconds(1));
            await Eventually.SettleAsync();
            await healthy.DidNotReceiveWithAnyArgs().PruneAsync(default, Ct);

            time.Advance(TimeSpan.FromSeconds(1));

            await Eventually.AssertAsync(() => healthy.ReceivedCalls().Any(), "healthy task ran");
            await failing.Received(1).PruneAsync(Now + RetentionService.InitialDelay, Arg.Any<CancellationToken>());
            Assert.False(service.ExecuteTask?.IsFaulted);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
