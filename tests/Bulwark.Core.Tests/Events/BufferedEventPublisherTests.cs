using Bulwark.Core.Events;

namespace Bulwark.Core.Tests.Events;

public sealed class BufferedEventPublisherTests
{
    private static SecurityEvent Event(int n) => new()
    {
        OccurredAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
        Category = EventCategories.Compliance,
        Kind = EventKinds.ComplianceStatusChanged,
        Severity = EventSeverity.Info,
        Outcome = EventOutcome.Observed,
        Summary = $"事件 {n}",
    };

    [Fact]
    public void TryPublish_QueueFull_ReturnsFalseAndCountsDropped()
    {
        var publisher = new BufferedEventPublisher(capacity: 2);

        Assert.True(publisher.TryPublish(Event(1)));
        Assert.True(publisher.TryPublish(Event(2)));
        Assert.False(publisher.TryPublish(Event(3)));
        Assert.False(publisher.TryPublish(Event(4)));

        Assert.Equal(2, publisher.TakeDroppedCount());
        Assert.True(publisher.Reader.TryRead(out var first));
        Assert.Equal("事件 1", first.Summary);
    }

    [Fact]
    public void TakeDroppedCount_AfterTaking_ResetsToZero()
    {
        var publisher = new BufferedEventPublisher(capacity: 1);
        publisher.TryPublish(Event(1));
        publisher.TryPublish(Event(2));

        Assert.Equal(1, publisher.TakeDroppedCount());
        Assert.Equal(0, publisher.TakeDroppedCount());
    }

    [Fact]
    public void TryPublish_SpaceFreedByReader_AcceptsAgain()
    {
        var publisher = new BufferedEventPublisher(capacity: 1);
        publisher.TryPublish(Event(1));
        Assert.False(publisher.TryPublish(Event(2)));

        Assert.True(publisher.Reader.TryRead(out _));

        Assert.True(publisher.TryPublish(Event(3)));
    }

    [Fact]
    public void Constructor_Default_HasCapacityOfTenThousand()
    {
        var publisher = new BufferedEventPublisher();

        for (var i = 0; i < BufferedEventPublisher.DefaultCapacity; i++)
        {
            Assert.True(publisher.TryPublish(Event(i)));
        }

        Assert.False(publisher.TryPublish(Event(-1)));
    }
}
