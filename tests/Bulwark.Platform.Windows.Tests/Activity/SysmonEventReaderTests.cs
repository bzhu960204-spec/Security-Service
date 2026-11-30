using Bulwark.Platform.Windows.Activity;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Platform.Windows.Tests.Activity;

public sealed class SysmonEventReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void EventsAfterQuery_RecordId_FiltersEvents1And3AfterIt() =>
        Assert.Equal("*[System[(EventID=1 or EventID=3) and EventRecordID > 123]]", SysmonEventReader.EventsAfterQuery(123));

    [Fact]
    public void AnyAfterQuery_RecordId_HasNoEventIdFilter() =>
        Assert.Equal("*[System[EventRecordID > 123]]", SysmonEventReader.AnyAfterQuery(123));

    [Theory]
    [InlineData(100L, 101L)]
    [InlineData(100L, null)]
    public void FindGap_NextRecordFollowsOrNoNewRecords_NoGap(long after, long? first) =>
        Assert.Null(SysmonEventReader.FindGap(after, first));

    [Fact]
    public void FindGap_RecordsOverwritten_ReturnsMissingRange()
    {
        var gap = SysmonEventReader.FindGap(100, 250);

        Assert.NotNull(gap);
        Assert.Equal(101, gap.Value.From);
        Assert.Equal(249, gap.Value.To);
    }

    [Theory]
    [InlineData(500L, 40L)]
    [InlineData(500L, 0L)]
    public void FindReset_SavedPositionAboveNewest_ReturnsOldAndNewPosition(long after, long newest)
    {
        var reset = SysmonEventReader.FindReset(after, newest);

        Assert.NotNull(reset);
        Assert.Equal(after, reset.Value.From);
        Assert.Equal(newest, reset.Value.To);
    }

    [Theory]
    [InlineData(500L, 500L)]
    [InlineData(500L, 600L)]
    [InlineData(0L, 0L)]
    public void FindReset_SavedPositionNotAboveNewest_NoReset(long after, long newest) =>
        Assert.Null(SysmonEventReader.FindReset(after, newest));

    [Fact]
    public async Task ReadAsync_InvalidArguments_Throw()
    {
        var reader = new SysmonEventReader(NullLogger<SysmonEventReader>.Instance);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadAsync(0, 0, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadAsync(-1, 10, Ct));
    }
}
