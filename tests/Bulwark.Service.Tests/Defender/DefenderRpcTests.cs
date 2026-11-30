using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Events;
using Bulwark.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

namespace Bulwark.Service.Tests.Defender;

/// <summary>Defender RPC：通过真实用户管道往返。Defender 客户端替换为假实现，绝不发起真实扫描。</summary>
public sealed class DefenderRpcTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StartDefenderScan_UserPipe_AppliedShowsInStatusAndWritesAudit()
    {
        var client = new ScriptedDefenderClient();
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton<IDefenderClient>(client);
        });
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        try
        {
            var result = await connection.User.StartDefenderScanAsync(new StartDefenderScanRequest { Kind = Contracts.DefenderScanKind.Quick }, Ct);

            Assert.Equal(MutationDispositionValue.Applied, result.Disposition);
            var status = await connection.User.GetDefenderStatusAsync(Ct);
            Assert.True(status.Available);
            Assert.Equal(DefenderOperationKind.QuickScan, status.CurrentScan?.Operation);

            var conflict = await Assert.ThrowsAsync<BulwarkRpcException>(
                () => connection.User.StartDefenderScanAsync(new StartDefenderScanRequest { Kind = Contracts.DefenderScanKind.Full }, Ct));
            Assert.Equal(RpcErrorCodes.Conflict, conflict.Code);

            var audits = await server.Host.Services.GetRequiredService<IEventStore>()
                .QueryAsync(new EventQuery { Category = EventCategories.Audit }, Ct);
            var audit = Assert.Single(audits, e => e.Kind == EventKinds.UserStartDefenderScan);
            Assert.False(string.IsNullOrEmpty(audit.ActorSid));
            Assert.False(string.IsNullOrEmpty(audit.CorrelationId));
            Assert.Contains("\"Result\":\"Applied\"", audit.DataJson, StringComparison.Ordinal);
        }
        finally
        {
            client.ScanRelease.TrySetResult();
        }
    }

    [Fact]
    public async Task GetDefenderThreats_UserPipe_RoundTrips()
    {
        var client = Substitute.For<IDefenderClient>();
        client.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(ScriptedDefenderClient.Status());
        client.GetThreatsAsync(Arg.Any<CancellationToken>()).Returns([ScriptedDefenderClient.Threat(42, 3)]);
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton<IDefenderClient>(client);
        });
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var threats = await connection.User.GetDefenderThreatsAsync(Ct);

        var threat = Assert.Single(threats);
        Assert.Equal(42, threat.ThreatId);
        Assert.Equal("已隔离", threat.ActionTaken);
        // 用户管道上不含资源（文件路径），ADR-0009 §6
        var json = JsonSerializer.Serialize(threats, BulwarkJson.Options);
        Assert.DoesNotContain("resources", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eicar.com", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\\", json, StringComparison.OrdinalIgnoreCase);
    }
}
