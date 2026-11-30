using Bulwark.Contracts;
using Bulwark.Core.Activity;
using Bulwark.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

namespace Bulwark.Service.Tests.Activity;

/// <summary>行为日志 RPC：通过真实管道往返（检测器替换为假实现，不读真实系统）。</summary>
public sealed class ActivityApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<IpcTestServer> StartAsync(ISysmonDetector detector) =>
        IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton(detector);
        });

    private static ISysmonDetector NotInstalled()
    {
        var detector = Substitute.For<ISysmonDetector>();
        detector.DetectAsync(Arg.Any<CancellationToken>()).Returns(new SysmonStatus(
            SysmonState.NotInstalled, null, null, SysmonConfigState.Unknown, @"C:\Bulwark\sysmon\bulwark-sysmon.xml"));
        return detector;
    }

    [Fact]
    public async Task GetSysmonStatus_NotInstalled_ReturnsStateAndInstallCommand()
    {
        await using var server = await StartAsync(NotInstalled());
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var status = await connection.User.GetSysmonStatusAsync(Ct);

        Assert.Equal(SysmonStateValue.NotInstalled, status.State);
        Assert.Equal(@"Sysmon64.exe -accepteula -i ""C:\Bulwark\sysmon\bulwark-sysmon.xml""", status.InstallCommand);
    }

    [Fact]
    public async Task QueryActivity_EmptyDatabase_ReturnsEmptyPages()
    {
        await using var server = await StartAsync(NotInstalled());
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var processes = await connection.User.QueryProcessActivityAsync(new ActivityQuery { ImageContains = "50%_\\" }, Ct);
        var connections = await connection.User.QueryNetworkActivityAsync(new ActivityQuery(), Ct);

        Assert.Empty(processes.Items);
        Assert.Null(processes.NextBeforeId);
        Assert.Empty(connections.Items);
    }

    [Fact]
    public async Task QueryProcessActivity_LimitOutOfRange_InvalidArgument()
    {
        await using var server = await StartAsync(NotInstalled());
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() =>
            connection.User.QueryProcessActivityAsync(new ActivityQuery { Limit = ActivityQuery.MaxLimit + 1 }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.Code);
    }
}
