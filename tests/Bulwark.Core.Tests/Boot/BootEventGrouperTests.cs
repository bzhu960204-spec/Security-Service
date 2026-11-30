using Bulwark.Core.Boot;

namespace Bulwark.Core.Tests.Boot;

public sealed class BootEventGrouperTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    private static RawBootEvent Boot(int minutes, long bootTimeMs, DateTimeOffset? startedAt = null)
    {
        var fields = new Dictionary<string, object>
        {
            [BootEventIds.BootTime] = (uint)bootTimeMs,
            [BootEventIds.MainPathBootTime] = 20000u,
            [BootEventIds.BootPostBootTime] = 5000u,
        };
        if (startedAt is { } started)
        {
            fields[BootEventIds.BootStartTime] = started;
        }

        return new RawBootEvent(BootEventIds.BootCompleted, T0.AddMinutes(minutes), fields);
    }

    private static RawBootEvent Degradation(int eventId, int minutes, string? name, long degradationMs, long totalMs = 9000) =>
        new(
            eventId,
            T0.AddMinutes(minutes),
            name is null
                ? new Dictionary<string, object> { [BootEventIds.TotalTime] = totalMs, [BootEventIds.DegradationTime] = degradationMs }
                : new Dictionary<string, object>
                {
                    [BootEventIds.Name] = name,
                    [BootEventIds.FriendlyName] = name + " 友好名",
                    [BootEventIds.TotalTime] = (uint)totalMs,
                    [BootEventIds.DegradationTime] = (uint)degradationMs,
                });

    [Fact]
    public void Group_MultipleBoots_GroupsDegradationsUntilNextBootAndReturnsNewestFirst()
    {
        // 故意打乱顺序：分组前按时间排序
        var events = new[]
        {
            Degradation(BootEventIds.Driver, 61, "b.sys", 500),
            Boot(0, 30000),
            Degradation(BootEventIds.Application, 1, "a.exe", 1000),
            Boot(60, 45000),
            Degradation(BootEventIds.Service, 2, "svc", 2000),
        };

        var boots = BootEventGrouper.Group(events);

        Assert.Equal(2, boots.Count);
        Assert.Equal(45000, boots[0].BootTimeMs);
        Assert.Equal("b.sys", Assert.Single(boots[0].Degradations).Name);
        Assert.Equal(30000, boots[1].BootTimeMs);
        Assert.Equal(["svc", "a.exe"], boots[1].Degradations.Select(d => d.Name));
        Assert.Equal(20000, boots[1].MainPathBootTimeMs);
        Assert.Equal(5000, boots[1].PostBootTimeMs);
    }

    [Fact]
    public void Group_EventsBeforeFirstBoot_AreDropped()
    {
        var events = new[]
        {
            Degradation(BootEventIds.Application, 0, "orphan.exe", 9999),
            Boot(1, 30000),
            Degradation(BootEventIds.Application, 2, "kept.exe", 100),
        };

        var boot = Assert.Single(BootEventGrouper.Group(events));

        Assert.Equal("kept.exe", Assert.Single(boot.Degradations).Name);
    }

    [Fact]
    public void Group_NoBootEvent_ReturnsEmpty()
    {
        Assert.Empty(BootEventGrouper.Group([Degradation(BootEventIds.Driver, 0, "x.sys", 10)]));
    }

    [Theory]
    [InlineData(101, BootDegradationKind.Application)]
    [InlineData(102, BootDegradationKind.Driver)]
    [InlineData(103, BootDegradationKind.Service)]
    [InlineData(106, BootDegradationKind.Other)]
    [InlineData(107, BootDegradationKind.Other)]
    [InlineData(108, BootDegradationKind.Other)]
    [InlineData(109, BootDegradationKind.Other)]
    [InlineData(110, BootDegradationKind.Other)]
    public void Group_DegradationEvent_MapsToKind(int eventId, BootDegradationKind expected)
    {
        var boot = Assert.Single(BootEventGrouper.Group([Boot(0, 30000), Degradation(eventId, 1, "item", 10)]));

        Assert.Equal(expected, Assert.Single(boot.Degradations).Kind);
    }

    [Theory]
    [InlineData(104)]
    [InlineData(105)]
    [InlineData(111)]
    public void Group_UnrelatedEventId_IsIgnored(int eventId)
    {
        var boot = Assert.Single(BootEventGrouper.Group([Boot(0, 30000), Degradation(eventId, 1, "item", 10)]));

        Assert.Empty(boot.Degradations);
    }

    [Fact]
    public void Group_Degradations_SortedByDegradationTimeDescending()
    {
        var events = new[]
        {
            Boot(0, 30000),
            Degradation(BootEventIds.Application, 1, "small", 100),
            Degradation(BootEventIds.Driver, 2, "large", 3000),
            Degradation(BootEventIds.Service, 3, "medium", 1500),
        };

        var boot = Assert.Single(BootEventGrouper.Group(events));

        Assert.Equal(["large", "medium", "small"], boot.Degradations.Select(d => d.Name));
        Assert.Equal(3000, boot.Degradations[0].DegradationTimeMs);
        Assert.Equal(9000, boot.Degradations[0].TotalTimeMs);
        Assert.Equal("large 友好名", boot.Degradations[0].FriendlyName);
    }

    [Fact]
    public void Group_BootStartTime_UsedWhenPresentOtherwiseTimeCreated()
    {
        var started = T0.AddMinutes(-1);

        var boots = BootEventGrouper.Group([Boot(0, 30000, started), Boot(60, 30000)]);

        Assert.Equal(T0.AddMinutes(60), boots[0].BootStartedAt);
        Assert.Equal(started, boots[1].BootStartedAt);
    }

    [Fact]
    public void Group_OtherEventWithoutName_UsesDescriptiveName()
    {
        var boot = Assert.Single(BootEventGrouper.Group([Boot(0, 30000), Degradation(106, 1, null, 10)]));

        var item = Assert.Single(boot.Degradations);
        Assert.Equal("后台优化", item.Name);
        Assert.Null(item.FriendlyName);
        Assert.Equal(10, item.DegradationTimeMs);
    }
}
