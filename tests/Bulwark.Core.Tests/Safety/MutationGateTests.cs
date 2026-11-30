using Bulwark.Core.Events;
using Bulwark.Core.Safety;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Core.Tests.Safety;

public sealed class MutationGateTests : IDisposable
{
    private static readonly MutationContext Context = new("corr-1", "S-1-5-21-1", "user");

    private readonly FakeTimeProvider _time = new();
    private readonly InMemoryMutationStore _store = new();
    private readonly RecordingEventStore _events = new();
    private readonly RecordingUndoHandler _undo = new();
    private readonly MutableModeProvider _modes = new();
    private readonly MutationGate _gate;

    public MutationGateTests()
    {
        _gate = new MutationGate(_modes, _store, _events, [_undo], _time, NullLogger<MutationGate>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    [Theory]
    [InlineData(MutationKind.Intercept)]
    [InlineData(MutationKind.Remediate)]
    [InlineData(MutationKind.Operate)]
    public async Task Execute_Disabled_SkipsWithoutCallsOrEvents(MutationKind kind)
    {
        _modes.Mode = FeatureMode.Disabled;
        var mutation = new RecordingMutation(kind);

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Skipped, outcome.Disposition);
        Assert.Empty(mutation.Calls);
        Assert.Empty(_events.Events);
        Assert.Empty(_store.Records);
    }

    [Theory]
    [InlineData(FeatureMode.Audit, MutationKind.Intercept)]
    [InlineData(FeatureMode.Learn, MutationKind.Intercept)]
    [InlineData(FeatureMode.Audit, MutationKind.Remediate)]
    public async Task Execute_AuditOrLearn_SimulatesWithoutCallingMutation(FeatureMode mode, MutationKind kind)
    {
        _modes.Mode = mode;
        var mutation = new RecordingMutation(kind, "foo");

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Simulated, outcome.Disposition);
        Assert.Equal(mode, outcome.EffectiveMode);
        Assert.Empty(mutation.Calls);
        Assert.Empty(_store.Records);
        var e = Assert.Single(_events.Events);
        Assert.Equal(EventCategories.Mutation, e.Category);
        Assert.Equal(EventKinds.MutationSimulated, e.Kind);
        Assert.Equal(EventOutcome.Simulated, e.Outcome);
        Assert.Equal("已记录（只记录模式）：本应改动 foo", e.Summary);
        Assert.Equal("corr-1", e.CorrelationId);
    }

    [Fact]
    public async Task Execute_Enforce_CapturesThenAppliesAndRecordsApplied()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Remediate, "foo");

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.Equal(["capture:foo", "apply:foo", "applied:foo"], mutation.Calls);
        var record = Assert.Single(_store.Records);
        Assert.Equal(outcome.MutationRecordId, record.Id);
        Assert.Equal(MutationStatus.Applied, record.Status);
        Assert.NotNull(record.Undo);
        Assert.Equal("user", record.Trigger);
        Assert.Equal("S-1-5-21-1", record.ActorSid);
        Assert.Equal(EventKinds.MutationApplied, Assert.Single(_events.Events).Kind);
    }

    [Fact]
    public async Task Execute_EnforceApplyInProgress_RecordIsPendingDuringApply()
    {
        _modes.Mode = FeatureMode.Enforce;
        MutationStatus? statusDuringApply = null;
        var mutation = new RecordingMutation(MutationKind.Intercept)
        {
            OnApply = () =>
            {
                statusDuringApply = _store.Records.Single().Status;
                return Task.CompletedTask;
            },
        };

        await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationStatus.Pending, statusDuringApply);
    }

    [Fact]
    public async Task Execute_CaptureThrows_DoesNotApplyAndFails()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Intercept) { CaptureThrows = new IOException("no backup") };

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        Assert.DoesNotContain(mutation.Calls, c => c.StartsWith("apply", StringComparison.Ordinal));
        Assert.Empty(_store.Records);
        Assert.Equal(EventKinds.MutationFailed, Assert.Single(_events.Events).Kind);
    }

    [Fact]
    public async Task Execute_RemediateWithNullUndo_DoesNotApplyAndFails()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Remediate, returnNullUndo: true);

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        Assert.Equal(["capture:m"], mutation.Calls);
        Assert.Empty(_store.Records);
    }

    [Fact]
    public async Task Execute_InterceptWithNullUndo_AppliesAndRecordsNoUndo()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Intercept, returnNullUndo: true);

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        var record = Assert.Single(_store.Records);
        Assert.Null(record.Undo);
        Assert.Equal(MutationStatus.Applied, record.Status);
    }

    [Fact]
    public async Task Execute_ApplyThrows_RecordsFailed()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Intercept) { ApplyThrows = new UnauthorizedAccessException("denied") };

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        var record = Assert.Single(_store.Records);
        Assert.Equal(MutationStatus.Failed, record.Status);
        Assert.Equal("denied", record.Error);
        Assert.Equal(EventKinds.MutationFailed, Assert.Single(_events.Events).Kind);
    }

    [Theory]
    [InlineData(FeatureMode.Audit)]
    [InlineData(FeatureMode.Learn)]
    public async Task Execute_OperateInAuditOrLearn_Executes(FeatureMode mode)
    {
        _modes.Mode = mode;
        var mutation = new RecordingMutation(MutationKind.Operate, returnNullUndo: true);

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.Contains("applied:m", mutation.Calls);
    }

    [Fact]
    public async Task Execute_ConcurrentCalls_RunSerially()
    {
        _modes.Mode = FeatureMode.Enforce;
        var calls = new List<string>();
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstApplying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new RecordingMutation(MutationKind.Intercept, "a")
        {
            Calls = calls,
            OnApply = async () =>
            {
                firstApplying.SetResult();
                await releaseFirst.Task;
            },
        };
        var second = new RecordingMutation(MutationKind.Intercept, "b") { Calls = calls };

        var firstTask = _gate.ExecuteAsync(first, Context, Ct);
        await firstApplying.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        var secondTask = _gate.ExecuteAsync(second, Context, Ct);
        await Task.Delay(100, Ct);
        lock (calls)
        {
            Assert.DoesNotContain("capture:b", calls);
        }

        releaseFirst.SetResult();
        await Task.WhenAll(firstTask, secondTask);

        Assert.Equal(["capture:a", "apply:a", "applied:a", "capture:b", "apply:b", "applied:b"], calls);
    }

    [Fact]
    public async Task Execute_ModeChangesBetweenCalls_UsesNewMode()
    {
        _modes.Mode = FeatureMode.Enforce;
        var first = await _gate.ExecuteAsync(new RecordingMutation(MutationKind.Intercept), Context, Ct);
        _modes.Mode = FeatureMode.Audit;

        var second = await _gate.ExecuteAsync(new RecordingMutation(MutationKind.Intercept), Context, Ct);

        Assert.Equal(MutationDisposition.Applied, first.Disposition);
        Assert.Equal(MutationDisposition.Simulated, second.Disposition);
        // Enforce 的调用读两次（进入闸门时、备份之后），Audit 的调用读一次
        Assert.Equal(3, _modes.Calls);
    }

    [Theory]
    [InlineData(FeatureMode.Disabled, MutationDisposition.Skipped)]
    [InlineData(FeatureMode.Audit, MutationDisposition.Simulated)]
    public async Task Execute_CeilingLoweredDuringCapture_DoesNotApply(FeatureMode loweredTo, MutationDisposition expected)
    {
        // T0.11 R1：备份期间紧急开关降低了上限，闸门不能再按进入时读到的 Enforce 执行
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Intercept) { OnCapture = () => _modes.Mode = loweredTo };

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal(expected, outcome.Disposition);
        Assert.Equal(loweredTo, outcome.EffectiveMode);
        Assert.Equal(["capture:m"], mutation.Calls);
        Assert.Empty(_store.Records);
    }

    [Fact]
    public async Task WaitForIdle_MutationInProgress_CompletesOnlyAfterItFinishes()
    {
        _modes.Mode = FeatureMode.Enforce;
        var applying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mutation = new RecordingMutation(MutationKind.Intercept)
        {
            OnApply = async () =>
            {
                applying.SetResult();
                await release.Task;
            },
        };
        var execute = _gate.ExecuteAsync(mutation, Context, Ct);
        await applying.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        var idle = _gate.WaitForIdleAsync(Ct);
        await Task.Delay(100, Ct);
        Assert.False(idle.IsCompleted);

        release.SetResult();
        await idle.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(MutationStatus.Applied, _store.Records.Single().Status);
        Assert.Equal(MutationDisposition.Applied, (await execute).Disposition);
    }

    [Fact]
    public async Task Execute_CancelledToken_Throws()
    {
        _modes.Mode = FeatureMode.Enforce;
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var mutation = new RecordingMutation(MutationKind.Intercept);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _gate.ExecuteAsync(mutation, Context, cts.Token));

        Assert.Empty(mutation.Calls);
    }

    [Fact]
    public async Task Revert_AppliedRecord_CallsHandlerAndMarksReverted()
    {
        _modes.Mode = FeatureMode.Enforce;
        var applied = await _gate.ExecuteAsync(new RecordingMutation(MutationKind.Remediate, "foo"), Context, Ct);
        _modes.Mode = FeatureMode.Disabled;

        var id = Assert.NotNull(applied.MutationRecordId);

        var outcome = await _gate.RevertAsync(id, Context with { Trigger = "panic" }, Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.Equal(["{\"name\":\"foo\"}"], _undo.Reverted);
        Assert.Equal(MutationStatus.Reverted, _store.Records.Single().Status);
        Assert.Equal(EventKinds.MutationReverted, _events.Events[^1].Kind);
    }

    [Fact]
    public async Task Revert_NoHandlerForUndoType_FailsAndMarksRevertFailed()
    {
        var id = _store.Add(AppliedRecord(new UndoRecord("unknown.type", "{}")));

        var outcome = await _gate.RevertAsync(id, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        Assert.Equal(MutationStatus.RevertFailed, _store.Records.Single().Status);
        Assert.Equal(EventKinds.MutationRevertFailed, Assert.Single(_events.Events).Kind);
    }

    [Theory]
    [InlineData(MutationStatus.Failed)]
    [InlineData(MutationStatus.Reverted)]
    [InlineData(MutationStatus.Pending)]
    public async Task Revert_StatusNotRevertible_FailsWithoutChangingRecord(MutationStatus status)
    {
        var id = _store.Add(AppliedRecord(new UndoRecord("test.undo", "{}")) with { Status = status });

        var outcome = await _gate.RevertAsync(id, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        Assert.Equal("该改动不可撤销", outcome.Error);
        Assert.Equal(status, _store.Records.Single().Status);
        Assert.Empty(_undo.Reverted);
    }

    [Fact]
    public async Task Revert_MissingRecord_Fails()
    {
        var outcome = await _gate.RevertAsync(123, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
    }

    [Fact]
    public async Task Execute_ApplyCancelled_MarksRecordUnknownAndRethrows()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Remediate) { ApplyThrows = new OperationCanceledException() };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _gate.ExecuteAsync(mutation, Context, Ct));

        // 本次运行中的紧急开关能撤销它（T0.11 O2）
        var record = Assert.Single(_store.Records);
        Assert.Equal(MutationStatus.Unknown, record.Status);
        Assert.Equal(record.Id, Assert.Single(await _store.GetRevertibleAsync(Ct)).Id);
    }

    [Fact]
    public async Task Execute_ApplyThrows_ErrorIsFixedTextWithoutExceptionMessage()
    {
        _modes.Mode = FeatureMode.Enforce;
        var mutation = new RecordingMutation(MutationKind.Intercept) { ApplyThrows = new IOException(@"secret C:\Users\x\path") };

        var outcome = await _gate.ExecuteAsync(mutation, Context, Ct);

        Assert.Equal("执行失败", outcome.Error);
        Assert.Contains("secret", _store.Records.Single().Error, StringComparison.Ordinal);
        var e = Assert.Single(_events.Events);
        Assert.DoesNotContain("secret", e.DataJson, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", e.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revert_HandlerThrows_ErrorIsFixedTextWithoutExceptionMessage()
    {
        using var gate = new MutationGate(
            _modes,
            _store,
            _events,
            [new RecordingUndoHandler { FailWhen = _ => true }],
            _time,
            NullLogger<MutationGate>.Instance);
        var id = _store.Add(AppliedRecord(new UndoRecord("test.undo", "{}")));

        var outcome = await gate.RevertAsync(id, Context, Ct);

        Assert.Equal(MutationDisposition.Failed, outcome.Disposition);
        Assert.Equal("撤销失败", outcome.Error);
        var record = _store.Records.Single();
        Assert.Equal(MutationStatus.RevertFailed, record.Status);
        Assert.Contains("revert failed", record.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("revert failed", Assert.Single(_events.Events).DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revert_NoHandlerForUndoType_ErrorDoesNotExposeUndoType()
    {
        var id = _store.Add(AppliedRecord(new UndoRecord("internal.type", "{}")));

        var outcome = await _gate.RevertAsync(id, Context, Ct);

        Assert.Equal("没有对应的撤销程序", outcome.Error);
        Assert.Contains("internal.type", _store.Records.Single().Error, StringComparison.Ordinal);
    }

    // 评审 R2：Cli 超时或 Ctrl+C 取消调用时，已经开始的撤销必须完成并记录，而不是停在一半
    [Fact]
    public async Task Revert_CallerCancelsWhileHandlerRuns_RevertCompletesAndIsRecorded()
    {
        var handler = new BlockingUndoHandler();
        using var gate = new MutationGate(_modes, _store, _events, [handler], _time, NullLogger<MutationGate>.Instance);
        var id = _store.Add(AppliedRecord(new UndoRecord(BlockingUndoHandler.Type, "{}")));
        using var cts = new CancellationTokenSource();

        var revert = gate.RevertAsync(id, Context, cts.Token);
        await handler.Started.Task.WaitAsync(Ct);
        await cts.CancelAsync();
        handler.Release.SetResult();
        var outcome = await revert;

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.False(handler.ReceivedToken.CanBeCanceled);
        Assert.Equal(MutationStatus.Reverted, _store.Records.Single().Status);
        Assert.Contains(_events.Events, e => e.Kind == EventKinds.MutationReverted);
    }

    private MutationRecord AppliedRecord(UndoRecord? undo) => new()
    {
        Feature = RecordingMutation.TestFeature,
        Kind = MutationKind.Intercept,
        Subject = "s",
        Description = "改动",
        Undo = undo,
        Status = MutationStatus.Applied,
        Trigger = "auto",
        CreatedAt = _time.GetUtcNow(),
    };

    private sealed class MutableModeProvider : IFeatureModeProvider
    {
        public FeatureMode Mode { get; set; } = FeatureMode.Audit;

        public int Calls { get; private set; }

        public FeatureMode GetEffectiveMode(FeatureId feature)
        {
            Calls++;
            return Mode;
        }
    }

    private sealed class BlockingUndoHandler : IUndoHandler
    {
        public const string Type = "test.blocking";

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken ReceivedToken { get; private set; }

        public string UndoType => Type;

        public async Task RevertAsync(UndoRecord undo, CancellationToken cancellationToken)
        {
            ReceivedToken = cancellationToken;
            Started.SetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }
    }
}
