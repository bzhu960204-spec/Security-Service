using Bulwark.Contracts;
using Bulwark.Core.Events;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Ipc;
using Bulwark.Service.Features;
using Bulwark.Service.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using StreamJsonRpc;

using ContractFeatureMode = Bulwark.Contracts.FeatureMode;
using CoreFeatureMode = Bulwark.Core.Safety.FeatureMode;

namespace Bulwark.Service.Tests.Ipc;

/// <summary>新的管理员方法与关联 ID（T1.18 §4、§6）。单元测试用测试构造的 AdminCaller，不需要提权。</summary>
public sealed class AdminApiFeatureTests
{
    private static readonly FeatureDescriptor TestFeature = new(new FeatureId("test.feature"), "测试功能", "用于测试的功能");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<IpcTestServer> StartAsync(Action<IServiceCollection>? extra = null, params (string Name, string Value)[] environment) =>
        IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use(environment)(services);
            services.AddFeatureDescriptor(TestFeature);
            extra?.Invoke(services);
        });

    private static AdminApiTarget CreateTarget(IpcTestServer server) =>
        ActivatorUtilities.CreateInstance<AdminApiTarget>(
            server.Host.Services,
            new AdminCaller(TestCallers.Create(PipeChannel.Admin, elevated: true)));

    private static async Task<IReadOnlyList<SecurityEvent>> AuditEventsAsync(IpcTestServer server, string kind)
    {
        var events = await server.Host.Services.GetRequiredService<IEventStore>()
            .QueryAsync(new EventQuery { Category = EventCategories.Audit }, Ct);
        return [.. events.Where(e => e.Kind == kind)];
    }

    [Fact]
    public async Task SetFeatureMode_UnregisteredFeature_NotFound()
    {
        await using var server = await StartAsync();

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => CreateTarget(server).SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = "not.registered", Mode = ContractFeatureMode.Audit }, Ct));

        Assert.Equal(RpcErrorCodes.NotFound, ex.ErrorCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bad Id")]
    [InlineData("a..b")]
    public async Task SetFeatureMode_MalformedFeatureId_InvalidArgument(string feature)
    {
        await using var server = await StartAsync();

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => CreateTarget(server).SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = feature, Mode = ContractFeatureMode.Audit }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }

    [Fact]
    public async Task SetFeatureMode_UndefinedMode_InvalidArgument()
    {
        await using var server = await StartAsync();

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() => CreateTarget(server).SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = TestFeature.Id.Value, Mode = (ContractFeatureMode)99 }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }

    [Fact]
    public async Task SetFeatureMode_Enforce_PersistsAndWritesAuditButCeilingStillClamps()
    {
        await using var server = await StartAsync();
        var correlation = server.Host.Services.GetRequiredService<RpcCallContext>();
        correlation.Set("corr-mode");

        await CreateTarget(server).SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = TestFeature.Id.Value, Mode = ContractFeatureMode.Enforce }, Ct);

        var settings = server.Host.Services.GetRequiredService<ISettingsStore>();
        Assert.Equal(CoreFeatureMode.Enforce, await settings.GetAsync<CoreFeatureMode?>("feature.test.feature.mode", Ct));
        var status = server.Host.Services.GetRequiredService<FeatureSupervisor>().GetStatuses().Single(s => s.Id == TestFeature.Id);
        Assert.Equal(CoreFeatureMode.Enforce, status.ConfiguredMode);
        // 没有受信任的 safety.json，上限是 ObserveOnly：设为 Enforce 不会提高上限（ADR-0009 §1.3）
        Assert.Equal(CoreFeatureMode.Audit, status.EffectiveMode);

        var audit = Assert.Single(await AuditEventsAsync(server, EventKinds.AdminSetFeatureMode));
        Assert.Equal("corr-mode", audit.CorrelationId);
        Assert.Equal(TestFeature.Id, audit.Feature);
        Assert.Contains("succeeded", audit.DataJson, StringComparison.Ordinal);
        Assert.Contains("Enforce", audit.DataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestartFeature_CeilingOff_FeatureDisabled()
    {
        await using var server = await StartAsync(environment: ("BULWARK_SAFETY_CEILING", "Off"));

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() =>
            CreateTarget(server).RestartFeatureAsync(new FeatureRequest { Feature = TestFeature.Id.Value }, Ct));

        Assert.Equal(RpcErrorCodes.FeatureDisabled, ex.ErrorCode);
    }

    [Fact]
    public async Task RestartFeature_Enabled_WritesAudit()
    {
        await using var server = await StartAsync();

        await CreateTarget(server).RestartFeatureAsync(new FeatureRequest { Feature = TestFeature.Id.Value }, Ct);

        var audit = Assert.Single(await AuditEventsAsync(server, EventKinds.AdminRestartFeature));
        Assert.Contains("succeeded", audit.DataJson, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task RevertMutation_NonPositiveId_InvalidArgument(long id)
    {
        await using var server = await StartAsync();

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() =>
            CreateTarget(server).RevertMutationAsync(new RevertMutationRequest { MutationId = id }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.ErrorCode);
    }

    [Fact]
    public async Task RevertMutation_MissingRecord_NotFound()
    {
        await using var server = await StartAsync();

        var ex = await Assert.ThrowsAsync<LocalRpcException>(() =>
            CreateTarget(server).RevertMutationAsync(new RevertMutationRequest { MutationId = 42 }, Ct));

        Assert.Equal(RpcErrorCodes.NotFound, ex.ErrorCode);
    }

    [Fact]
    public async Task RevertMutation_AppliedRecord_RevertsThroughGateWithCorrelationIdAndAudit()
    {
        var undo = new RecordingUndoHandler();
        await using var server = await StartAsync(services => services.AddSingleton<IUndoHandler>(undo));
        var store = server.Host.Services.GetRequiredService<IMutationStore>();
        var id = await store.InsertPendingAsync(
            new MutationRecord
            {
                Feature = TestFeature.Id,
                Kind = MutationKind.Remediate,
                Subject = "subject",
                Description = "测试改动",
                Undo = new UndoRecord(RecordingUndoHandler.Type, "{}"),
                Status = MutationStatus.Pending,
                Trigger = "auto",
                CreatedAt = DateTimeOffset.UtcNow,
            },
            Ct);
        await store.MarkAppliedAsync(id, DateTimeOffset.UtcNow, Ct);
        server.Host.Services.GetRequiredService<RpcCallContext>().Set("corr-revert");

        var result = await CreateTarget(server).RevertMutationAsync(new RevertMutationRequest { MutationId = id }, Ct);

        Assert.Equal(MutationDispositionValue.Applied, result.Disposition);
        Assert.Equal(id, result.MutationId);
        Assert.Equal("已撤销", result.Message);
        Assert.Equal(1, undo.Calls);
        Assert.Equal(MutationStatus.Reverted, (await store.GetAsync(id, Ct))?.Status);
        var audit = Assert.Single(await AuditEventsAsync(server, EventKinds.AdminRevertMutation));
        Assert.Equal("corr-revert", audit.CorrelationId);
        var events = await server.Host.Services.GetRequiredService<IEventStore>()
            .QueryAsync(new EventQuery { Category = EventCategories.Mutation }, Ct);
        var reverted = Assert.Single(events, e => e.Kind == EventKinds.MutationReverted);
        Assert.Equal("corr-revert", reverted.CorrelationId);
    }

    [Fact]
    public async Task Panic_InRpcCallContext_AuditAndGateEventsCarrySameCorrelationId()
    {
        await using var server = await StartAsync();
        server.Host.Services.GetRequiredService<RpcCallContext>().Set("corr-panic");

        await CreateTarget(server).PanicAsync(new PanicRequest { Reason = "测试" }, Ct);

        var audits = await AuditEventsAsync(server, EventKinds.AdminPanic);
        Assert.Equal(2, audits.Count);
        Assert.All(audits, e => Assert.Equal("corr-panic", e.CorrelationId));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task AdminPipe_SetFeatureModeFails_AuditAndErrorDataShareCorrelationId()
    {
        TestEnvironment.SkipUnlessElevated();
        var settings = Substitute.For<ISettingsStore>();
        settings.SetAsync(Arg.Any<string>(), Arg.Any<CoreFeatureMode>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IOException("disk"));
        await using var server = await StartAsync(services => services.AddSingleton(settings));
        await using var admin = await server.ConnectAsync(PipeChannel.Admin, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => admin.Admin.SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = TestFeature.Id.Value, Mode = ContractFeatureMode.Disabled }, Ct));

        Assert.Equal(RpcErrorCodes.InternalError, ex.Code);
        Assert.False(string.IsNullOrEmpty(ex.CorrelationId));
        var audit = Assert.Single(await AuditEventsAsync(server, EventKinds.AdminSetFeatureMode));
        Assert.Equal(ex.CorrelationId, audit.CorrelationId);
        Assert.Contains("failed", audit.DataJson, StringComparison.Ordinal);
        Assert.DoesNotContain("disk", ex.Message, StringComparison.Ordinal);
    }

    private sealed class RecordingUndoHandler : IUndoHandler
    {
        public const string Type = "test.undo";

        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public string UndoType => Type;

        public Task RevertAsync(UndoRecord undo, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.CompletedTask;
        }
    }
}
