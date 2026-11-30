using Bulwark.Core.Events;
using Bulwark.Core.Safety;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Core.Tests.Safety;

public sealed class PanicCoordinatorTests : IDisposable
{
    private static readonly MutationContext Context = new("corr-p", "S-1-5-21-500", "user");

    private readonly FakeTimeProvider _time = new();
    private readonly InMemoryMutationStore _store = new();
    private readonly RecordingEventStore _events = new();
    private readonly RecordingUndoHandler _undo;
    private readonly FakePanicFlag _flag = new();
    private readonly SafetyState _state = new(SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full }));
    private readonly MutationGate _gate;

    public PanicCoordinatorTests()
    {
        _undo = new RecordingUndoHandler { FailWhen = u => u.PayloadJson == "fail" };
        _gate = new MutationGate(
            new FeatureModeProvider(new Dictionary<FeatureId, FeatureMode>(), _state),
            _store,
            _events,
            [_undo],
            _time,
            NullLogger<MutationGate>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    [Fact]
    public async Task Trigger_RevertsRevertibleRecordsNewestFirstAndSkipsNonRevertible()
    {
        AddApplied("first");
        AddApplied(null);
        AddApplied("second");
        _store.Add(Record("failed-before", MutationStatus.Failed));
        AddApplied("third");

        var outcome = await Create().TriggerAsync("测试", Context);

        Assert.Equal(["third", "second", "first"], _undo.Reverted);
        Assert.Equal(3, outcome.RevertedCount);
        Assert.Equal(0, outcome.FailedCount);
    }

    [Fact]
    public async Task Trigger_OneRevertFails_ContinuesWithOthers()
    {
        AddApplied("a");
        AddApplied("fail");
        AddApplied("c");

        var outcome = await Create().TriggerAsync(null, Context);

        Assert.Equal(["c", "a"], _undo.Reverted);
        Assert.Equal(2, outcome.RevertedCount);
        Assert.Equal(1, outcome.FailedCount);
        Assert.Contains(outcome.Items, i => !i.Succeeded);
    }

    [Fact]
    public async Task Trigger_PanicHandlerFails_OtherHandlersStillRun()
    {
        var ran = new List<string>();
        var handlers = new IPanicHandler[]
        {
            new TestPanicHandler("one", () => throw new InvalidOperationException("boom")),
            new TestPanicHandler("two", () => { ran.Add("two"); return Task.CompletedTask; }),
        };

        var outcome = await Create(handlers).TriggerAsync(null, Context);

        Assert.Equal(["two"], ran);
        Assert.Equal(1, outcome.FailedCount);
    }

    [Fact]
    public async Task Trigger_WhenReturned_CeilingIsOffAndFlagWritten()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = Create([new TestPanicHandler("wait", () => release.Task)]);

        var task = coordinator.TriggerAsync("原因", Context);

        Assert.Equal(SafetyCeiling.Off, _state.Current.Ceiling);
        Assert.Equal(SafetyCeiling.Off, _state.Current.Sources.Single(s => s.Name == SafetySourceNames.RuntimePanic).Ceiling);
        Assert.Equal("原因", _flag.Reason);
        Assert.True(_flag.Exists());
        Assert.True(coordinator.IsInProgress);
        release.SetResult();
        await task;
        Assert.False(coordinator.IsInProgress);
    }

    [Fact]
    public async Task Trigger_FlagWriteFails_StillLowersCeiling()
    {
        _flag.Throws = true;

        await Create().TriggerAsync(null, Context);

        Assert.Equal(SafetyCeiling.Off, _state.Current.Ceiling);
    }

    [Fact]
    public async Task Trigger_CallerStopsWaiting_RevertStillCompletes()
    {
        AddApplied("x");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = Create([new TestPanicHandler("wait", () => release.Task)]);
        using var callerCts = new CancellationTokenSource();

        var task = coordinator.TriggerAsync(null, Context);
        await callerCts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.WaitAsync(callerCts.Token));
        release.SetResult();
        var outcome = await task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(1, outcome.RevertedCount);
        Assert.Equal(["x"], _undo.Reverted);
    }

    [Fact]
    public async Task Trigger_WhileInProgress_ReturnsSameTask()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = Create([new TestPanicHandler("wait", () => release.Task)]);

        var first = coordinator.TriggerAsync(null, Context);
        var second = coordinator.TriggerAsync(null, Context);

        Assert.Same(first, second);
        release.SetResult();
        await first;
    }

    [Fact]
    public async Task Trigger_Completed_WritesCriticalAuditEvent()
    {
        AddApplied("x");

        await Create().TriggerAsync("理由", Context);

        var audit = Assert.Single(_events.Events, e => e.Kind == EventKinds.AdminPanic);
        Assert.Equal(EventCategories.Audit, audit.Category);
        Assert.Equal(EventSeverity.Critical, audit.Severity);
        Assert.Equal("S-1-5-21-500", audit.ActorSid);
        using var data = System.Text.Json.JsonDocument.Parse(audit.DataJson ?? "{}");
        Assert.Equal("理由", data.RootElement.GetProperty("Reason").GetString());
    }

    [Fact]
    public async Task Trigger_RevertsUseRuntimeContextWithPanicTrigger()
    {
        AddApplied("x");

        await Create().TriggerAsync(null, Context);

        Assert.Contains(_events.Events, e => e.Kind == EventKinds.MutationReverted && (e.DataJson ?? string.Empty).Contains("\"panic\"", StringComparison.Ordinal));
    }

    private PanicCoordinator Create(IEnumerable<IPanicHandler>? handlers = null) =>
        new(_flag, _state, _store, _gate, handlers ?? [], _events, _time, NullLogger<PanicCoordinator>.Instance, CancellationToken.None);

    private void AddApplied(string? payload) =>
        _store.Add(Record(payload, MutationStatus.Applied));

    private MutationRecord Record(string? payload, MutationStatus status) => new()
    {
        Feature = RecordingMutation.TestFeature,
        Kind = MutationKind.Intercept,
        Subject = "s",
        Description = $"改动 {payload}",
        Undo = payload is null ? null : new UndoRecord("test.undo", payload),
        Status = status,
        Trigger = "auto",
        CreatedAt = _time.GetUtcNow(),
    };

    private sealed class FakePanicFlag : IPanicFlagStore
    {
        private bool _exists;

        public bool Throws { get; set; }

        public string? Reason { get; private set; }

        public bool Exists() => _exists;

        public void Write(string? reason, DateTimeOffset at)
        {
            if (Throws)
            {
                throw new IOException("disk full");
            }

            Reason = reason;
            _exists = true;
        }

        public void Clear() => _exists = false;
    }

    private sealed class TestPanicHandler(string name, Func<Task> action) : IPanicHandler
    {
        public string Name => name;

        public Task ExecuteAsync(CancellationToken cancellationToken) => action();
    }
}
