using Bulwark.Core.Defender;
using Bulwark.Core.Safety;
using Bulwark.Core.Tests.Safety;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

namespace Bulwark.Core.Tests.Defender;

public sealed class DefenderMutationTests : IDisposable
{
    private static readonly MutationContext Context = new("corr-1", "S-1-5-21-1", "user");

    private readonly FakeTimeProvider _time = new();
    private readonly InMemoryMutationStore _store = new();
    private readonly RecordingEventStore _events = new();
    private readonly IFeatureModeProvider _modes = Substitute.For<IFeatureModeProvider>();
    private readonly IDefenderOperationRunner _runner = Substitute.For<IDefenderOperationRunner>();
    private readonly MutationGate _gate;

    public DefenderMutationTests()
    {
        _gate = new MutationGate(_modes, _store, _events, [], _time, NullLogger<MutationGate>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    public static TheoryData<string> Mutations => ["quick", "full", "custom", "update"];

    private ISystemMutation Create(string name) => name switch
    {
        "quick" => new DefenderScanMutation(DefenderScanKind.Quick, null, _runner),
        "full" => new DefenderScanMutation(DefenderScanKind.Full, null, _runner),
        "custom" => new DefenderScanMutation(DefenderScanKind.Custom, @"D:\Data", _runner),
        _ => new DefenderSignatureUpdateMutation(_runner),
    };

    [Theory]
    [MemberData(nameof(Mutations))]
    public async Task Execute_Disabled_SkipsWithoutStartingRunner(string name)
    {
        _modes.GetEffectiveMode(DefenderFeatureIds.Actions).Returns(FeatureMode.Disabled);

        var outcome = await _gate.ExecuteAsync(Create(name), Context, Ct);

        Assert.Equal(MutationDisposition.Skipped, outcome.Disposition);
        Assert.Empty(_runner.ReceivedCalls());
        Assert.Empty(_store.Records);
    }

    // Operate 类在只记录模式下照常执行（ADR-0004 §3）
    [Theory]
    [MemberData(nameof(Mutations))]
    public async Task Execute_Audit_StartsRunner(string name)
    {
        _modes.GetEffectiveMode(DefenderFeatureIds.Actions).Returns(FeatureMode.Audit);

        var outcome = await _gate.ExecuteAsync(Create(name), Context, Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.Single(_runner.ReceivedCalls());
        var record = Assert.Single(_store.Records);
        Assert.Equal(MutationKind.Operate, record.Kind);
        Assert.Null(record.Undo);
    }

    [Fact]
    public async Task Execute_Enforce_StartsRunnerWithMatchingOperation()
    {
        _modes.GetEffectiveMode(DefenderFeatureIds.Actions).Returns(FeatureMode.Enforce);

        await _gate.ExecuteAsync(Create("quick"), Context, Ct);
        await _gate.ExecuteAsync(Create("full"), Context, Ct);
        await _gate.ExecuteAsync(Create("custom"), Context, Ct);
        await _gate.ExecuteAsync(Create("update"), Context, Ct);

        Received.InOrder(() =>
        {
            _runner.Start(DefenderOperation.QuickScan, null, "user");
            _runner.Start(DefenderOperation.FullScan, null, "user");
            _runner.Start(DefenderOperation.CustomScan, @"D:\Data", "user");
            _runner.Start(DefenderOperation.SignatureUpdate, null, "user");
        });
        Assert.All(_store.Records, r => Assert.Equal(MutationStatus.Applied, r.Status));
    }

    [Theory]
    [MemberData(nameof(Mutations))]
    public async Task CaptureUndo_Always_ReturnsNull(string name)
    {
        var mutation = Create(name);

        Assert.Null(await mutation.CaptureUndoAsync(Ct));
        Assert.Equal(DefenderFeatureIds.Actions, mutation.Feature);
        Assert.Equal(MutationKind.Operate, mutation.Kind);
    }

    [Fact]
    public async Task Execute_ScanStillRunning_GateReturnsBeforeScanCompletes()
    {
        _modes.GetEffectiveMode(DefenderFeatureIds.Actions).Returns(FeatureMode.Enforce);
        var client = new FakeDefenderClient { ScanRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var stopping = new CancellationTokenSource();
        var runner = new DefenderOperationRunner(
            client,
            new RecordingEventPublisher(),
            new FixedCorrelationContext("corr-1"),
            _time,
            NullLogger<DefenderOperationRunner>.Instance,
            stopping.Token);

        var outcome = await _gate.ExecuteAsync(new DefenderScanMutation(DefenderScanKind.Full, null, runner), Context, Ct)
            .WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(MutationDisposition.Applied, outcome.Disposition);
        Assert.NotNull(runner.CurrentScan);
        await client.ScanEntered.Task.WaitAsync(Ct);
        Assert.NotNull(runner.CurrentScan);

        client.ScanRelease.SetResult();
        await runner.WhenIdleAsync().WaitAsync(Ct);
        Assert.Null(runner.CurrentScan);
    }

    [Fact]
    public void Constructor_PathDoesNotMatchKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DefenderScanMutation(DefenderScanKind.Custom, null, _runner));
        Assert.Throws<ArgumentException>(() => new DefenderScanMutation(DefenderScanKind.Quick, @"C:\", _runner));
    }
}
