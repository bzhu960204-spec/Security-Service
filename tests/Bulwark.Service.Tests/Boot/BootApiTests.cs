using Bulwark.Contracts;
using Bulwark.Core.Boot;
using Bulwark.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Service.Tests.Boot;

/// <summary>开机耗时 RPC：通过真实管道往返（读取器替换为假实现，不读真实系统）。</summary>
public sealed class BootApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<IpcTestServer> StartAsync(IBootPerformanceReader reader) =>
        IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton(reader);
        });

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(BootPerformanceRequest.MaxCount + 1)]
    public async Task GetBootPerformance_CountOutOfRange_InvalidArgument(int count)
    {
        var reader = Substitute.For<IBootPerformanceReader>();
        await using var server = await StartAsync(reader);
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() =>
            connection.User.GetBootPerformanceAsync(new BootPerformanceRequest { Count = count }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.Code);
        await reader.DidNotReceiveWithAnyArgs().ReadAsync(default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetBootPerformance_Unavailable_ReturnsAvailableFalse()
    {
        var reader = Substitute.For<IBootPerformanceReader>();
        reader.ReadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BootPerformanceUnavailableException("需要管理员权限才能读取开机性能诊断日志。"));
        await using var server = await StartAsync(reader);
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var info = await connection.User.GetBootPerformanceAsync(new BootPerformanceRequest(), Ct);

        Assert.False(info.Available);
        Assert.Equal("需要管理员权限才能读取开机性能诊断日志。", info.UnavailableReason);
        Assert.Empty(info.Boots);
        await reader.Received(1).ReadAsync(10, Arg.Any<CancellationToken>());
    }
}
