using Bulwark.Service.Hosting;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Service.Tests.Hosting;

public sealed class ProcessErrorLoggingTests
{
    [Fact]
    public void OnUnhandledException_Terminating_CallsFlushOnce()
    {
        var flushCount = 0;

        ProcessErrorLogging.OnUnhandledException(
            NullLogger.Instance, new InvalidOperationException("boom"), isTerminating: true, () => flushCount++);

        Assert.Equal(1, flushCount);
    }

    [Fact]
    public void OnUnhandledException_NotTerminating_DoesNotCallFlush()
    {
        var flushCount = 0;

        ProcessErrorLogging.OnUnhandledException(
            NullLogger.Instance, new InvalidOperationException("boom"), isTerminating: false, () => flushCount++);

        Assert.Equal(0, flushCount);
    }
}
