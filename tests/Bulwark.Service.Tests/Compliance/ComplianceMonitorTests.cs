using Bulwark.Core.Compliance;
using Bulwark.Service.Compliance;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Service.Tests.Compliance;

public sealed class ComplianceMonitorTests
{
    [Fact]
    public async Task RunAsync_RunsTwoMinutesAfterStartThenEverySixHours()
    {
        var time = new FakeTimeProvider();
        var runner = new CountingRunner();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var monitor = new ComplianceMonitor(runner, time, NullLogger<ComplianceMonitor>.Instance);

        var running = monitor.RunAsync(cts.Token);
        time.Advance(ComplianceMonitor.InitialDelay - TimeSpan.FromSeconds(1));
        await Eventually.SettleAsync();
        Assert.Equal(0, runner.Calls);

        time.Advance(TimeSpan.FromSeconds(1));
        await Eventually.AssertAsync(() => runner.Calls == 1, "first run");
        await Eventually.SettleAsync();

        time.Advance(ComplianceMonitor.Interval - TimeSpan.FromSeconds(1));
        await Eventually.SettleAsync();
        Assert.Equal(1, runner.Calls);
        time.Advance(TimeSpan.FromSeconds(1));
        await Eventually.AssertAsync(() => runner.Calls == 2, "second run");

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Equal(["auto", "auto"], runner.Triggers);
    }

    [Fact]
    public async Task RunAsync_RunnerThrows_KeepsRunning()
    {
        var time = new FakeTimeProvider();
        var runner = new CountingRunner { FailFirst = true };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var monitor = new ComplianceMonitor(runner, time, NullLogger<ComplianceMonitor>.Instance);

        var running = monitor.RunAsync(cts.Token);
        time.Advance(ComplianceMonitor.InitialDelay);
        await Eventually.AssertAsync(() => runner.Calls == 1, "first (failing) run");
        await Eventually.SettleAsync();
        Assert.False(running.IsCompleted);

        time.Advance(ComplianceMonitor.Interval);
        await Eventually.AssertAsync(() => runner.Calls == 2, "second run after failure");

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    private sealed class CountingRunner : IComplianceRunner
    {
        private readonly Lock _sync = new();
        private readonly List<string> _triggers = [];

        public bool FailFirst { get; init; }

        public int Calls
        {
            get
            {
                lock (_sync)
                {
                    return _triggers.Count;
                }
            }
        }

        public IReadOnlyList<string> Triggers
        {
            get
            {
                lock (_sync)
                {
                    return [.. _triggers];
                }
            }
        }

        public Task<ComplianceReport> RunAsync(string trigger, CancellationToken cancellationToken)
        {
            int count;
            lock (_sync)
            {
                _triggers.Add(trigger);
                count = _triggers.Count;
            }

            if (FailFirst && count == 1)
            {
                throw new InvalidOperationException("collection failed");
            }

            return Task.FromResult(new ComplianceReport
            {
                CollectedAt = DateTimeOffset.UnixEpoch,
                Overall = ComplianceStatus.Pass,
                Checks = [],
            });
        }
    }
}
