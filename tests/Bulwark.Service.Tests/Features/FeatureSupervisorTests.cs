using Bulwark.Contracts;
using Bulwark.Core.Safety;
using Bulwark.Service.Features;

using CoreFeatureState = Bulwark.Core.Features.FeatureState;
using FeatureMode = Bulwark.Core.Safety.FeatureMode;
using SafetyCeiling = Bulwark.Core.Safety.SafetyCeiling;

namespace Bulwark.Service.Tests.Features;

public sealed class FeatureSupervisorTests
{
    [Fact]
    public async Task Start_ConfiguredDisabled_DoesNotStartRunner()
    {
        var feature = new FakeFeature("test.alpha");
        await using var harness = new SupervisorHarness(feature);
        await harness.SetModeAsync(feature.Id, FeatureMode.Disabled);

        await harness.StartAsync();
        await Eventually.SettleAsync();

        Assert.Equal(0, feature.Starts);
        Assert.Equal(CoreFeatureState.Disabled, harness.Status(feature.Id).State);
    }

    [Fact]
    public async Task Start_DefaultAudit_StartsRunnerAndReportsRunning()
    {
        var feature = new FakeFeature("test.alpha");
        await using var harness = new SupervisorHarness(feature);

        await harness.StartAsync();

        await Eventually.AssertAsync(() => feature.Starts == 1, "runner started");
        var status = harness.Status(feature.Id);
        Assert.Equal(CoreFeatureState.Running, status.State);
        Assert.Equal(FeatureMode.Audit, status.EffectiveMode);
        Assert.True(status.HasRunner);
        await Eventually.AssertAsync(
            () => harness.Notifications.Published.Any(n => n.Topic == NotificationTopic.FeaturesChanged),
            "FeaturesChanged published");
    }

    [Fact]
    public async Task CeilingLoweredToOff_CancelsRunnerTokenAndReportsDisabled()
    {
        var feature = new FakeFeature("test.alpha");
        await using var harness = new SupervisorHarness(feature);
        await harness.StartAsync();
        await Eventually.AssertAsync(() => feature.Starts == 1, "runner started");

        harness.State.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "测试");

        await Eventually.AssertAsync(() => feature.LastToken.IsCancellationRequested, "token cancelled");
        await Eventually.AssertAsync(() => harness.Status(feature.Id).State == CoreFeatureState.Disabled, "state Disabled");
        Assert.Equal(1, feature.Starts);
        Assert.Equal(0, harness.Status(feature.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task ModeChangedToDisabledAndBack_StopsThenStartsAgain()
    {
        var feature = new FakeFeature("test.alpha");
        await using var harness = new SupervisorHarness(feature);
        await harness.StartAsync();
        await Eventually.AssertAsync(() => feature.Starts == 1, "runner started");

        await harness.SetModeAsync(feature.Id, FeatureMode.Disabled);
        await Eventually.AssertAsync(() => harness.Status(feature.Id).State == CoreFeatureState.Disabled, "stopped");
        await harness.SetModeAsync(feature.Id, FeatureMode.Audit);

        await Eventually.AssertAsync(() => feature.Starts == 2, "restarted");
        Assert.Equal(CoreFeatureState.Running, harness.Status(feature.Id).State);
    }

    [Fact]
    public async Task RunnerThrows_RetriesAfterBackoffAndStopsAfterFiveFailures()
    {
        var feature = new FakeFeature("test.alpha") { Behavior = FakeFeature.AlwaysThrows };
        await using var harness = new SupervisorHarness(feature);
        await harness.StartAsync();

        var expectedDelays = new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10) };
        for (var failure = 1; failure <= 4; failure++)
        {
            await Eventually.AssertAsync(() => harness.Status(feature.Id).ConsecutiveFailures == failure, $"failure {failure} recorded");
            var status = harness.Status(feature.Id);
            Assert.Equal(CoreFeatureState.Faulted, status.State);
            Assert.Equal(FeatureSupervisor.RetryingError, status.LastError);
            Assert.Equal(harness.Time.GetUtcNow() + expectedDelays[failure - 1], status.NextRetryAt);

            // 差 1 秒不重启
            harness.Time.Advance(expectedDelays[failure - 1] - TimeSpan.FromSeconds(1));
            await Eventually.SettleAsync();
            Assert.Equal(failure, feature.Starts);

            harness.Time.Advance(TimeSpan.FromSeconds(1));
            await Eventually.AssertAsync(() => feature.Starts == failure + 1, $"restart {failure + 1}");
        }

        await Eventually.AssertAsync(() => harness.Status(feature.Id).ConsecutiveFailures == 5, "fifth failure recorded");
        var final = harness.Status(feature.Id);
        Assert.Equal(CoreFeatureState.Faulted, final.State);
        Assert.Equal(FeatureSupervisor.GaveUpError, final.LastError);
        Assert.Null(final.NextRetryAt);

        harness.Time.Advance(TimeSpan.FromHours(1));
        await Eventually.SettleAsync();
        Assert.Equal(5, feature.Starts);
    }

    [Fact]
    public async Task RunnerReturnsWithoutCancellation_TreatedAsFailure()
    {
        var feature = new FakeFeature("test.alpha") { Behavior = (_, _) => Task.CompletedTask };
        await using var harness = new SupervisorHarness(feature);

        await harness.StartAsync();

        await Eventually.AssertAsync(() => harness.Status(feature.Id).ConsecutiveFailures == 1, "failure recorded");
        Assert.Equal(CoreFeatureState.Faulted, harness.Status(feature.Id).State);
    }

    [Fact]
    public async Task RunnerHealthyForTenMinutes_ResetsFailureCount()
    {
        var feature = new FakeFeature("test.alpha")
        {
            Behavior = (attempt, token) => attempt == 1 ? throw new InvalidOperationException("boom") : FakeFeature.RunUntilCancelledAsync(token),
        };
        await using var harness = new SupervisorHarness(feature);
        await harness.StartAsync();
        await Eventually.AssertAsync(() => harness.Status(feature.Id).NextRetryAt is not null, "retry scheduled");
        harness.Time.Advance(TimeSpan.FromSeconds(5));
        await Eventually.AssertAsync(() => feature.Starts == 2, "restarted");
        Assert.Equal(1, harness.Status(feature.Id).ConsecutiveFailures);

        harness.Time.Advance(FeatureSupervisor.HealthyRunDuration);

        await Eventually.AssertAsync(() => harness.Status(feature.Id).ConsecutiveFailures == 0, "failure count reset");
        Assert.Equal(CoreFeatureState.Running, harness.Status(feature.Id).State);
    }

    [Fact]
    public async Task OneRunnerFaults_OtherRunnerKeepsRunning()
    {
        var broken = new FakeFeature("test.broken") { Behavior = FakeFeature.AlwaysThrows };
        var healthy = new FakeFeature("test.healthy");
        await using var harness = new SupervisorHarness(broken, healthy);

        await harness.StartAsync();

        await Eventually.AssertAsync(() => harness.Status(broken.Id).State == CoreFeatureState.Faulted, "broken faulted");
        await Eventually.AssertAsync(() => healthy.Starts == 1, "healthy started");
        Assert.Equal(CoreFeatureState.Running, harness.Status(healthy.Id).State);
        Assert.False(healthy.LastToken.IsCancellationRequested);
    }

    [Fact]
    public async Task RestartAsync_AfterGivingUp_ClearsCountAndStartsAgain()
    {
        var feature = new FakeFeature("test.alpha")
        {
            Behavior = (attempt, token) => attempt <= 5 ? throw new InvalidOperationException("boom") : FakeFeature.RunUntilCancelledAsync(token),
        };
        await using var harness = new SupervisorHarness(feature);
        await harness.StartAsync();
        for (var i = 0; i < FeatureSupervisor.Backoff.Length; i++)
        {
            var failures = i + 1;
            await Eventually.AssertAsync(
                () => harness.Status(feature.Id) is { NextRetryAt: not null } s && s.ConsecutiveFailures == failures,
                $"retry {failures} scheduled");
            harness.Time.Advance(FeatureSupervisor.Backoff[i]);
        }

        await Eventually.AssertAsync(() => harness.Status(feature.Id).LastError == FeatureSupervisor.GaveUpError, "gave up");

        await harness.Supervisor.RestartAsync(feature.Id, TestContext.Current.CancellationToken);

        await Eventually.AssertAsync(() => feature.Starts == 6, "restarted by admin");
        var status = harness.Status(feature.Id);
        Assert.Equal(CoreFeatureState.Running, status.State);
        Assert.Equal(0, status.ConsecutiveFailures);
        Assert.Null(status.LastError);
    }

    [Fact]
    public async Task RestartAsync_EffectiveModeDisabled_Throws()
    {
        var feature = new FakeFeature("test.alpha");
        await using var harness = new SupervisorHarness(feature);
        await harness.SetModeAsync(feature.Id, FeatureMode.Disabled);
        await harness.StartAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Supervisor.RestartAsync(feature.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FeatureWithoutRunner_ReportsRunningOrDisabledByMode()
    {
        var descriptor = SupervisorHarness.Descriptor("test.passive");
        await using var harness = new SupervisorHarness([descriptor], []);
        await harness.StartAsync();

        var status = harness.Status(descriptor.Id);
        Assert.False(status.HasRunner);
        Assert.Equal(CoreFeatureState.Running, status.State);

        harness.State.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, "测试");

        Assert.Equal(CoreFeatureState.Disabled, harness.Status(descriptor.Id).State);
    }
}
