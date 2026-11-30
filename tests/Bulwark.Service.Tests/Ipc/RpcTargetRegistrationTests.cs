using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Nerdbank.Streams;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class RpcTargetRegistrationTests
{
    private sealed class TargetWithExtraMethod : IUserApi
    {
        private readonly string extra = "extra";

        public Task<ServerInfo> GetServerInfoAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SafetyStatus> GetSafetyStatusAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FeatureInfo>> GetFeaturesAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<EventPage> QueryEventsAsync(EventQueryRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<EventStats> GetEventStatsAsync(EventStatsRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MutationPage> QueryMutationsAsync(MutationQueryRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ComplianceReportInfo?> GetComplianceReportAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ComplianceReportInfo> RunComplianceCheckAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DefenderStatusInfo> GetDefenderStatusAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DefenderThreatInfo>> GetDefenderThreatsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MutationResult> StartDefenderScanAsync(StartDefenderScanRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MutationResult> UpdateDefenderSignaturesAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AutostartListInfo> GetAutostartEntriesAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<BootPerformanceInfo> GetBootPerformanceAsync(BootPerformanceRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SysmonStatusInfo> GetSysmonStatusAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ProcessActivityPage> QueryProcessActivityAsync(ActivityQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<NetworkActivityPage> QueryNetworkActivityAsync(ActivityQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CallerInfo> WhoAmIAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new CallerInfo
            {
                UserName = "TEST\\user",
                UserSid = "S-1-5-21-1-2-3-1001",
                IsElevatedAdministrator = false,
                IsLocalSystem = false,
                ProcessId = 1234,
                Channel = "User",
            });

        // 不在契约接口中，不能被远程调用
        public Task<string> ExtraAsync(CancellationToken cancellationToken) => Task.FromResult(extra);
    }

    [Fact]
    public async Task Register_PublicMethodOutsideContract_IsNotCallable()
    {
        var (serverStream, clientStream) = FullDuplexStream.CreatePair();
        using var server = new JsonRpc(new HeaderDelimitedMessageHandler(serverStream, BulwarkJson.CreateFormatter()));
        using var client = new JsonRpc(new HeaderDelimitedMessageHandler(clientStream, BulwarkJson.CreateFormatter()));
        RpcTargetRegistration.Register(server, [new RpcTarget(new TargetWithExtraMethod(), typeof(IUserApi), RpcMethodNames.UserPrefix)]);
        server.StartListening();
        client.StartListening();
        var cancellationToken = TestContext.Current.CancellationToken;

        var info = await client.InvokeWithCancellationAsync<CallerInfo>("user.whoAmI", cancellationToken: cancellationToken);

        Assert.Equal("S-1-5-21-1-2-3-1001", info.UserSid);
        await Assert.ThrowsAsync<RemoteMethodNotFoundException>(
            () => client.InvokeWithCancellationAsync<string>("user.extra", cancellationToken: cancellationToken));
    }

    [Fact]
    public void Register_TargetDoesNotImplementContract_Throws()
    {
        var (serverStream, _) = FullDuplexStream.CreatePair();
        using var server = new JsonRpc(new HeaderDelimitedMessageHandler(serverStream, BulwarkJson.CreateFormatter()));

        Assert.Throws<InvalidOperationException>(
            () => RpcTargetRegistration.Register(server, [new RpcTarget(new object(), typeof(IUserApi), RpcMethodNames.UserPrefix)]));
    }

    [Fact]
    public void Register_ContractIsNotInterface_Throws()
    {
        var (serverStream, _) = FullDuplexStream.CreatePair();
        using var server = new JsonRpc(new HeaderDelimitedMessageHandler(serverStream, BulwarkJson.CreateFormatter()));

        Assert.Throws<InvalidOperationException>(
            () => RpcTargetRegistration.Register(server, [new RpcTarget(new TargetWithExtraMethod(), typeof(TargetWithExtraMethod), RpcMethodNames.UserPrefix)]));
    }
}
