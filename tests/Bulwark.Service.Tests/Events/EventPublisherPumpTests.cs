using Bulwark.Core.Events;
using Bulwark.Service.Events;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Service.Tests.Events;

public sealed class EventPublisherPumpTests
{
    [Fact]
    public async Task Pump_QueuedEvents_WritesThemInOneBatch()
    {
        var publisher = new BufferedEventPublisher();
        var store = new RecordingEventStore();
        for (var i = 0; i < 3; i++)
        {
            publisher.TryPublish(RecordingEventStore.Event($"事件 {i}"));
        }

        using var pump = new EventPublisherPump(publisher, store, TimeProvider.System, NullLogger<EventPublisherPump>.Instance);
        await pump.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await Eventually.AssertAsync(() => store.EventCount == 3, "events written");
            var batch = Assert.Single(store.Batches);
            Assert.Equal(["事件 0", "事件 1", "事件 2"], batch.Select(e => e.Summary));
        }
        finally
        {
            await pump.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Pump_MoreThanBatchSize_SplitsIntoBatchesOfAtMost500()
    {
        var publisher = new BufferedEventPublisher();
        var store = new RecordingEventStore();
        for (var i = 0; i < 1_200; i++)
        {
            publisher.TryPublish(RecordingEventStore.Event($"事件 {i}"));
        }

        using var pump = new EventPublisherPump(publisher, store, TimeProvider.System, NullLogger<EventPublisherPump>.Instance);
        await pump.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await Eventually.AssertAsync(() => store.EventCount == 1_200, "events written");
            Assert.All(store.Batches, b => Assert.InRange(b.Count, 1, EventPublisherPump.MaxBatchSize));
            Assert.Equal(3, store.Batches.Count);
        }
        finally
        {
            await pump.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Pump_WriteFails_DropsBatchWithoutThrowingAndKeepsRunning()
    {
        var publisher = new BufferedEventPublisher();
        var store = new RecordingEventStore { FailNextAppend = true };
        publisher.TryPublish(RecordingEventStore.Event("丢弃"));

        using var pump = new EventPublisherPump(publisher, store, TimeProvider.System, NullLogger<EventPublisherPump>.Instance);
        await pump.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await Eventually.AssertAsync(() => !store.FailNextAppend, "first write attempted");
            publisher.TryPublish(RecordingEventStore.Event("保留"));

            await Eventually.AssertAsync(() => store.EventCount == 1, "second batch written");
            Assert.Equal("保留", store.Batches.Single().Single().Summary);
            Assert.False(pump.ExecuteTask?.IsFaulted);
        }
        finally
        {
            await pump.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Pump_Stopping_WritesRemainingQueuedEvents()
    {
        var publisher = new BufferedEventPublisher();
        var store = new RecordingEventStore();
        using var pump = new EventPublisherPump(publisher, store, TimeProvider.System, NullLogger<EventPublisherPump>.Instance);
        await pump.StartAsync(TestContext.Current.CancellationToken);
        await Eventually.SettleAsync();

        for (var i = 0; i < 10; i++)
        {
            publisher.TryPublish(RecordingEventStore.Event($"事件 {i}"));
        }

        await pump.StopAsync(CancellationToken.None);

        Assert.Equal(10, store.EventCount);
    }
}
