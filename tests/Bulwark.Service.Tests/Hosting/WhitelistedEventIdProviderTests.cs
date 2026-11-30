using Bulwark.Service.Hosting;

using Serilog.Events;

namespace Bulwark.Service.Tests.Hosting;

public sealed class WhitelistedEventIdProviderTests
{
    private readonly WhitelistedEventIdProvider _provider = new();

    [Fact]
    public void ComputeEventId_WhitelistedId_ReturnsId() =>
        Assert.Equal(3002, _provider.ComputeEventId(CreateEvent(EventId(3002))));

    [Fact]
    public void ComputeEventId_SourceGeneratedHashId_ReturnsZero() =>
        Assert.Equal(0, _provider.ComputeEventId(CreateEvent(EventId(1211495886))));

    [Fact]
    public void ComputeEventId_NoEventId_ReturnsZero() =>
        Assert.Equal(0, _provider.ComputeEventId(CreateEvent()));

    [Fact]
    public void ComputeEventId_EventIdNotStructure_ReturnsZero() =>
        Assert.Equal(0, _provider.ComputeEventId(CreateEvent(new LogEventProperty("EventId", new ScalarValue(3002)))));

    [Fact]
    public void ComputeEventId_IdNotInteger_ReturnsZero() =>
        Assert.Equal(0, _provider.ComputeEventId(CreateEvent(new LogEventProperty(
            "EventId",
            new StructureValue([new LogEventProperty("Id", new ScalarValue("3002"))])))));

    private static LogEventProperty EventId(int id) =>
        new("EventId", new StructureValue([new LogEventProperty("Id", new ScalarValue(id))]));

    private static LogEvent CreateEvent(params LogEventProperty[] properties) =>
        new(DateTimeOffset.UnixEpoch, LogEventLevel.Error, null, MessageTemplate.Empty, properties);
}
