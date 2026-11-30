using Bulwark.Core.Defender;
using Bulwark.Core.Events;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Core.Tests.Defender;

public sealed class DefenderOperationRunnerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDefenderClient _client = new();
    private readonly RecordingEventPublisher _events = new();
    private readonly CancellationTokenSource _stopping = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _stopping.Dispose();

    private DefenderOperationRunner CreateRunner(string? correlationId = "corr-1") => new(
        _client,
        _events,
        new FixedCorrelationContext(correlationId),
        _time,
        NullLogger<DefenderOperationRunner>.Instance,
        _stopping.Token);

    [Fact]
    public async Task Start_SameKindWhileRunning_Throws()
    {
        _client.ScanRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = CreateRunner();

        runner.Start(DefenderOperation.QuickScan, null, "user");

        Assert.Throws<InvalidOperationException>(() => runner.Start(DefenderOperation.FullScan, null, "user"));
        Assert.Throws<InvalidOperationException>(() => runner.Start(DefenderOperation.CustomScan, @"C:\Users", "user"));
        Assert.Equal(DefenderOperation.QuickScan, runner.CurrentScan?.Operation);

        _client.ScanRelease.SetResult();
        await runner.WhenIdleAsync().WaitAsync(Ct);
        Assert.Null(runner.CurrentScan);
    }

    [Fact]
    public async Task Start_ScanAndUpdate_CanRunAtTheSameTime()
    {
        _client.ScanRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.UpdateRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = CreateRunner();

        runner.Start(DefenderOperation.FullScan, null, "user");
        runner.Start(DefenderOperation.SignatureUpdate, null, "user");

        Assert.Equal(new DefenderOperationState(DefenderOperation.FullScan, _time.GetUtcNow(), "user"), runner.CurrentScan);
        Assert.Equal(DefenderOperation.SignatureUpdate, runner.CurrentUpdate?.Operation);
        Assert.Throws<InvalidOperationException>(() => runner.Start(DefenderOperation.SignatureUpdate, null, "user"));

        _client.ScanRelease.SetResult();
        _client.UpdateRelease.SetResult();
        await runner.WhenIdleAsync().WaitAsync(Ct);
        Assert.Null(runner.CurrentScan);
        Assert.Null(runner.CurrentUpdate);
        Assert.Equal(["scan:Full", "update"], _client.Calls.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Start_Completes_PublishesOneStartedAndOneCompletedEvent()
    {
        var runner = CreateRunner();

        runner.Start(DefenderOperation.QuickScan, null, "user");
        await runner.WhenIdleAsync().WaitAsync(Ct);

        Assert.Collection(
            _events.Events,
            started =>
            {
                Assert.Equal(EventCategories.Defender, started.Category);
                Assert.Equal(EventKinds.DefenderScanStarted, started.Kind);
                Assert.Equal(EventOutcome.Allowed, started.Outcome);
                Assert.Equal("快速扫描", started.Subject);
                Assert.Equal(DefenderFeatureIds.Actions, started.Feature);
                Assert.Equal("corr-1", started.CorrelationId);
                Assert.Contains("\"trigger\":\"user\"", started.DataJson, StringComparison.Ordinal);
            },
            completed =>
            {
                Assert.Equal(EventKinds.DefenderScanCompleted, completed.Kind);
                Assert.Equal(EventOutcome.Allowed, completed.Outcome);
                Assert.Equal("corr-1", completed.CorrelationId);
            });
    }

    [Fact]
    public async Task Start_SignatureUpdate_UsesScanEventKindsWithUpdateSubject()
    {
        var runner = CreateRunner(correlationId: null);

        runner.Start(DefenderOperation.SignatureUpdate, null, "user");
        await runner.WhenIdleAsync().WaitAsync(Ct);

        Assert.Equal([EventKinds.DefenderScanStarted, EventKinds.DefenderScanCompleted], _events.Events.Select(e => e.Kind));
        Assert.All(_events.Events, e => Assert.Equal("更新病毒库", e.Subject));
        // 不在 RPC 调用中：生成一个关联 ID，开始与结束事件相同
        Assert.False(string.IsNullOrEmpty(_events.Events[0].CorrelationId));
        Assert.Equal(_events.Events[0].CorrelationId, _events.Events[1].CorrelationId);
    }

    [Fact]
    public async Task Start_BackgroundTaskThrows_PublishesFailedCompletionWithoutFaultingTheTask()
    {
        _client.ScanThrows = new InvalidOperationException("WMI failed");
        var runner = CreateRunner();

        runner.Start(DefenderOperation.QuickScan, null, "user");
        var idle = runner.WhenIdleAsync();
        await idle.WaitAsync(Ct);

        Assert.True(idle.IsCompletedSuccessfully);
        var completed = _events.Events[^1];
        Assert.Equal(EventKinds.DefenderScanCompleted, completed.Kind);
        Assert.Equal(EventOutcome.Failed, completed.Outcome);
        Assert.Equal("扫描未完成", completed.Summary);
        Assert.DoesNotContain("WMI failed", completed.Summary, StringComparison.Ordinal);
        Assert.Null(runner.CurrentScan);
    }

    [Fact]
    public async Task Start_ServiceStopping_StopsWaitingAndPublishesFailedCompletion()
    {
        _client.ScanRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = CreateRunner();

        runner.Start(DefenderOperation.FullScan, null, "user");
        await _client.ScanEntered.Task.WaitAsync(Ct);
        await _stopping.CancelAsync();
        await runner.WhenIdleAsync().WaitAsync(Ct);

        Assert.Equal(EventOutcome.Failed, _events.Events[^1].Outcome);
        Assert.Null(runner.CurrentScan);
    }

    [Fact]
    public async Task StateChanged_HandlerThrows_OtherHandlersStillCalledAndOperationCompletes()
    {
        var runner = CreateRunner();
        var calls = 0;
        runner.StateChanged += (_, _) => throw new InvalidOperationException("subscriber failed");
        runner.StateChanged += (_, _) => Interlocked.Increment(ref calls);

        runner.Start(DefenderOperation.QuickScan, null, "user");
        await runner.WhenIdleAsync().WaitAsync(Ct);

        // 开始一次、结束一次
        Assert.Equal(2, Volatile.Read(ref calls));
        Assert.Equal(EventOutcome.Allowed, _events.Events[^1].Outcome);
    }

    [Fact]
    public async Task Start_CustomScan_PathOnlyInDataJsonNotInSubjectOrSummary()
    {
        var runner = CreateRunner();

        runner.Start(DefenderOperation.CustomScan, @"D:\Private\Alice", "user");
        await runner.WhenIdleAsync().WaitAsync(Ct);

        Assert.Equal(2, _events.Events.Count);
        Assert.All(_events.Events, e =>
        {
            Assert.Equal("自定义扫描", e.Subject);
            Assert.DoesNotContain("Alice", e.Summary, StringComparison.Ordinal);
            Assert.Contains(@"D:\\Private\\Alice", e.DataJson, StringComparison.Ordinal);
        });
        var mutation = new DefenderScanMutation(DefenderScanKind.Custom, @"D:\Private\Alice", runner);
        Assert.DoesNotContain("Alice", mutation.Subject, StringComparison.Ordinal);
        Assert.DoesNotContain("Alice", mutation.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Start_CustomScanWithoutPathOrOtherScanWithPath_Throws()
    {
        var runner = CreateRunner();

        Assert.Throws<ArgumentException>(() => runner.Start(DefenderOperation.CustomScan, null, "user"));
        Assert.Throws<ArgumentException>(() => runner.Start(DefenderOperation.QuickScan, @"C:\Users", "user"));
        Assert.Null(runner.CurrentScan);
        Assert.Empty(_events.Events);
    }
}
