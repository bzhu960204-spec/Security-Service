using Bulwark.Contracts;
using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Service.Events;

namespace Bulwark.Service.Tests.Events;

public sealed class EventContractMapperTests
{
    [Fact]
    public void ToContract_UnknownSeverity_IsCritical() =>
        Assert.Equal(EventSeverityLevel.Critical, EventContractMapper.ToContract((EventSeverity)99));

    [Fact]
    public void ToCore_UnknownSeverityFilter_IsCritical() =>
        Assert.Equal(EventSeverity.Critical, EventContractMapper.ToCore((EventSeverityLevel)99));

    [Fact]
    public void ToContract_UnknownOutcome_IsFailed() =>
        Assert.Equal(EventOutcomeValue.Failed, EventContractMapper.ToContract((EventOutcome)99));

    [Fact]
    public void ToContract_Event_DropsDataJsonAndActorSid()
    {
        var info = EventContractMapper.ToContract(new SecurityEvent
        {
            Id = 7,
            OccurredAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
            Category = EventCategories.Audit,
            Kind = EventKinds.AdminPanic,
            Severity = EventSeverity.Warning,
            Feature = new FeatureId("test.alpha"),
            Outcome = EventOutcome.Blocked,
            Subject = "subject",
            Summary = "摘要",
            DataJson = "{\"secret\":1}",
            CorrelationId = "corr",
            ActorSid = "S-1-5-21-1",
        });

        Assert.Equal(7, info.Id);
        Assert.Equal(EventSeverityLevel.Warning, info.Severity);
        Assert.Equal(EventOutcomeValue.Blocked, info.Outcome);
        Assert.Equal("test.alpha", info.Feature);
        Assert.Equal("corr", info.CorrelationId);
        Assert.DoesNotContain(typeof(SecurityEventInfo).GetProperties(), p => p.Name is "DataJson" or "ActorSid");
    }

    [Fact]
    public void ToContract_Counts_SplitsSeverities()
    {
        var stats = EventContractMapper.ToContract(new EventCounts(
            6,
            new Dictionary<string, long> { ["audit"] = 6 },
            new Dictionary<EventSeverity, long> { [EventSeverity.Info] = 1, [EventSeverity.Critical] = 5 }));

        Assert.Equal(6, stats.Total);
        Assert.Equal(1, stats.Info);
        Assert.Equal(0, stats.Warning);
        Assert.Equal(5, stats.Critical);
    }
}
