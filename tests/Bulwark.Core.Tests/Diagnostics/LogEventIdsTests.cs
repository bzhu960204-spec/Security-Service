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
}
