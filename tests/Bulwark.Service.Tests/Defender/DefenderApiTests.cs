using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Service.Defender;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Events;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using StreamJsonRpc;

using ContractScanKind = Bulwark.Contracts.DefenderScanKind;
using FeatureMode = Bulwark.Core.Safety.FeatureMode;

namespace Bulwark.Service.Tests.Defender;

public sealed class DefenderApiTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeOperationRunner _runner = new();
    private readonly RecordingEventStore _events = new();
    private readonly IFeatureModeProvider _modes = Substitute.For<IFeatureModeProvider>();
    private readonly IMutationStore _mutations = Substitute.For<IMutationStore>();
    private readonly ILocalDirectoryInspector _directories = Substitute.For<ILocalDirectoryInspector>();
    private readonly ICorrelationContext _correlation = Substitute.For<ICorrelationContext>();
    private readonly MutationGate _gate;
    private readonly DefenderApi _api;

    public DefenderApiTests()
    {
        _modes.GetEffectiveMode(Arg.Any<FeatureId>()).Returns(FeatureMode.Audit);
        _mutations.InsertPendingAsync(Arg.Any<MutationRecord>(), Arg.Any<CancellationToken>()).Returns(7L);
        _directories.Inspect(Arg.Any<string>()).Returns(LocalDirectoryStatus.Local);
        _correlation.CurrentCorrelationId.Returns("corr-1");
        _gate = new MutationGate(_modes, _mutations, _events, [], _time, NullLogger<MutationGate>.Instance);
        _api = new DefenderApi(
            Substitute.For<IDefenderClient>(),
            _runner,
            _gate,
            _directories,
            _events,
            _correlation,
            _time,
            NullLogger<DefenderApi>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CallerContext User => TestCallers.Create();

    private IReadOnlyList<SecurityEvent> Audits => [.. _events.Batches.SelectMany(b => b).Where(e => e.Category == EventCategories.Audit)];

    public void Dispose() => _gate.Dispose();

    [Fact]
    public async Task StartScan_AuditMode_StartsRunnerAndReturnsApplied()
    {
        var result = await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);

        Assert.Equal(MutationDispositionValue.Applied, result.Disposition);
        Assert.Equal(7L, result.MutationId);
        Assert.Equal(DefenderApi.ScanStartedText, result.Message);
        Assert.Equal([(DefenderOperation.QuickScan, (string?)null, "user")], _runner.Started);
    }

    [Fact]
    public async Task StartScan_SecondWithinOneMinute_IsRateLimitedThenAcceptedAfterAMinute()
    {
        await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);
        _runner.Finish();
        _time.Advance(DefenderApi.ScanInterval - TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.StartScanAsync(User, ContractScanKind.Full, Ct));

        Assert.Equal(RpcErrorCodes.RateLimited, ex.ErrorCode);
        Assert.Single(_runner.Started);

        _time.Advance(TimeSpan.FromSeconds(1));
        var result = await _api.StartScanAsync(User, ContractScanKind.Full, Ct);
        Assert.Equal(MutationDispositionValue.Applied, result.Disposition);
        Assert.Equal(DefenderOperation.FullScan, _runner.Started[^1].Operation);
    }

    [Fact]
    public async Task UpdateSignatures_SecondWithinFiveMinutes_IsRateLimited()
    {
        await _api.UpdateSignaturesAsync(User, Ct);
        _runner.Finish();
        _time.Advance(DefenderApi.UpdateInterval - TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.UpdateSignaturesAsync(User, Ct));

        Assert.Equal(RpcErrorCodes.RateLimited, ex.ErrorCode);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(MutationDispositionValue.Applied, (await _api.UpdateSignaturesAsync(User, Ct)).Disposition);
        Assert.Equal(2, _runner.Started.Count);
    }

    [Fact]
    public async Task StartScan_ScanInProgress_IsConflict()
    {
        await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);
        _time.Advance(TimeSpan.FromMinutes(10));

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.StartScanAsync(User, ContractScanKind.Quick, Ct));

        Assert.Equal(RpcErrorCodes.Conflict, ex.ErrorCode);
        Assert.Single(_runner.Started);
    }

    [Fact]
    public async Task UpdateSignatures_UpdateInProgress_IsConflictButScanIsAllowed()
    {
        await _api.UpdateSignaturesAsync(User, Ct);
        _time.Advance(TimeSpan.FromMinutes(10));

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.UpdateSignaturesAsync(User, Ct));

        Assert.Equal(RpcErrorCodes.Conflict, ex.ErrorCode);
        Assert.Equal(MutationDispositionValue.Applied, (await _api.StartScanAsync(User, ContractScanKind.Quick, Ct)).Disposition);
    }

    [Fact]
    public async Task StartScan_CeilingOff_ReturnsSkippedWithMessageAndDoesNotStart()
    {
        _modes.GetEffectiveMode(Arg.Any<FeatureId>()).Returns(FeatureMode.Disabled);

        var scan = await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);
        var update = await _api.UpdateSignaturesAsync(User, Ct);

        Assert.Equal(MutationDispositionValue.Skipped, scan.Disposition);
        Assert.Equal("壁垒已完全禁用，未执行", scan.Message);
        Assert.Equal(MutationDispositionValue.Skipped, update.Disposition);
        Assert.Equal("壁垒已完全禁用，未执行", update.Message);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task StartScan_Accepted_WritesAuditWithCallerSidAndResult()
    {
        await _api.StartScanAsync(User, ContractScanKind.Full, Ct);
        await _api.UpdateSignaturesAsync(User, Ct);

        var scan = Assert.Single(Audits, e => e.Kind == EventKinds.UserStartDefenderScan);
        Assert.Equal("S-1-5-21-1-2-3-1001", scan.ActorSid);
        Assert.Equal("corr-1", scan.CorrelationId);
        Assert.Equal(DefenderFeatureIds.Actions, scan.Feature);
        using (var data = JsonDocument.Parse(scan.DataJson!))
        {
            Assert.Equal("TEST\\user", data.RootElement.GetProperty("UserName").GetString());
            Assert.Equal(1234, data.RootElement.GetProperty("ProcessId").GetInt32());
            Assert.Equal("Full", data.RootElement.GetProperty("Kind").GetString());
            Assert.Equal("Applied", data.RootElement.GetProperty("Result").GetString());
        }

        var update = Assert.Single(Audits, e => e.Kind == EventKinds.UserUpdateDefenderSignatures);
        Assert.Equal("S-1-5-21-1-2-3-1001", update.ActorSid);
        Assert.Contains("\"Result\":\"Applied\"", update.DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartScan_Skipped_AuditRecordsSkippedResult()
    {
        _modes.GetEffectiveMode(Arg.Any<FeatureId>()).Returns(FeatureMode.Disabled);

        await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);

        var audit = Assert.Single(Audits);
        Assert.Contains("\"Result\":\"Skipped\"", audit.DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartScan_UndefinedKind_IsInvalidArgument()
    {
        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.StartScanAsync(User, (ContractScanKind)7, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task StartCustomScan_LocalDirectory_StartsCustomScanAndAuditsAsAdmin()
    {
        var admin = TestCallers.Create(PipeChannel.Admin, elevated: true);

        var result = await _api.StartCustomScanAsync(admin, @"D:\Data", Ct);

        Assert.Equal(MutationDispositionValue.Applied, result.Disposition);
        Assert.Equal([(DefenderOperation.CustomScan, (string?)@"D:\Data", "user")], _runner.Started);
        var audit = Assert.Single(Audits);
        Assert.Equal(EventKinds.AdminStartDefenderCustomScan, audit.Kind);
        Assert.Contains("\"Result\":\"Applied\"", audit.DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartCustomScan_ScanInProgress_IsConflictAndAudited()
    {
        await _api.StartScanAsync(User, ContractScanKind.Quick, Ct);

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.StartCustomScanAsync(User, @"D:\Data", Ct));

        Assert.Equal(RpcErrorCodes.Conflict, ex.ErrorCode);
        Assert.Single(_runner.Started);
        Assert.Contains(Audits, e => e.Kind == EventKinds.AdminStartDefenderCustomScan && e.DataJson!.Contains("\"Result\":\"Conflict\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartCustomScan_NetworkLocationInServiceView_IsInvalidArgument()
    {
        _directories.Inspect(@"Z:\Share").Returns(LocalDirectoryStatus.NetworkLocation);

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => _api.StartCustomScanAsync(User, @"Z:\Share", Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
        Assert.Empty(_runner.Started);
    }
}
