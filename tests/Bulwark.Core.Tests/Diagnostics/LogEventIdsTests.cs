using Bulwark.Core.Diagnostics;

namespace Bulwark.Core.Tests.Diagnostics;

public sealed class LogEventIdsTests
{
    [Fact]
    public void Constants_Always_MatchAdr0007()
    {
        Assert.Equal(1000, LogEventIds.ServiceStarted);
        Assert.Equal(1001, LogEventIds.ServiceStopped);
        Assert.Equal(1900, LogEventIds.Fatal);
        Assert.Equal(2001, LogEventIds.AuthAnomaly);
        Assert.Equal(3001, LogEventIds.SafetyCeilingLowered);
        Assert.Equal(3002, LogEventIds.UntrustedConfiguration);
    }

    [Theory]
    [InlineData(LogEventIds.ServiceStarted)]
    [InlineData(LogEventIds.ServiceStopped)]
    [InlineData(LogEventIds.Fatal)]
    [InlineData(LogEventIds.AuthAnomaly)]
    [InlineData(LogEventIds.SafetyCeilingLowered)]
    [InlineData(LogEventIds.UntrustedConfiguration)]
    public void IsDefined_DefinedConstant_ReturnsTrue(int id) =>
        Assert.True(LogEventIds.IsDefined(id));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1002)]
    [InlineData(3003)]
    [InlineData(-1000)]
    [InlineData(1211495886)]
    public void IsDefined_OtherValue_ReturnsFalse(int id) =>
        Assert.False(LogEventIds.IsDefined(id));
}
