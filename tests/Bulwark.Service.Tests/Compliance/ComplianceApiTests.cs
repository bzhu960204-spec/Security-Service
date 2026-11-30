using Bulwark.Contracts;
using Bulwark.Core.Compliance;
using Bulwark.Core.Events;
using Bulwark.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Tests.Compliance;

/// <summary>合规 RPC：通过真实管道往返（事实来源替换为假实现，不读真实系统）。</summary>
public sealed class ComplianceApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<IpcTestServer> StartAsync() =>
        IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton<IComplianceFactSource>(new FakeFactSource(TimeProvider.System));
        });

    [Fact]
    public async Task GetComplianceReport_NeverRun_ReturnsNull()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        Assert.Null(await connection.User.GetComplianceReportAsync(Ct));
    }

    [Fact]
    public async Task RunComplianceCheck_ReturnsTwentyChecksAndWritesAuditThenSecondCallIsRateLimited()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var report = await connection.User.RunComplianceCheckAsync(Ct);

        Assert.Equal(20, report.Checks.Count);
        // 事实全部不可用 → 规则为 Unknown（或不适用），不影响总体
        Assert.All(report.Checks, c => Assert.Contains(c.Status, new[] { ComplianceStatusValue.Unknown, ComplianceStatusValue.NotApplicable }));
        Assert.Equal(ComplianceStatusValue.Pass, report.Overall);
        var latest = await connection.User.GetComplianceReportAsync(Ct);
        Assert.Equal(report.CollectedAt, latest?.CollectedAt);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => connection.User.RunComplianceCheckAsync(Ct));
        Assert.Equal(RpcErrorCodes.RateLimited, ex.Code);

        var audits = await server.Host.Services.GetRequiredService<IEventStore>()
            .QueryAsync(new EventQuery { Category = EventCategories.Audit }, Ct);
        var audit = Assert.Single(audits, e => e.Kind == EventKinds.UserRunComplianceCheck);
        Assert.False(string.IsNullOrEmpty(audit.CorrelationId));
        Assert.False(string.IsNullOrEmpty(audit.ActorSid));
    }
}
