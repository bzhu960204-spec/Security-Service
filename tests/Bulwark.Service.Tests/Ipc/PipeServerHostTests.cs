using System.IO.Pipes;

using Bulwark.Core.Diagnostics;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Tests.Ipc;

public sealed class PipeServerHostTests
{
    private static CancellationTokenSource NewTimeout(int seconds = 30)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(seconds));
        return source;
    }

    [Fact]
    public async Task PipeServer_PipeAlreadyExists_FailsToStart()
    {
        using var timeout = NewTimeout();
        using var temp = TempDirectory.Create();
        var suffix = IpcTestServer.NewSuffix();

        // 模拟管道抢注：同名管道先被别人创建
        await using var squatter = new NamedPipeServerStream(
            PipeNames.Get(PipeChannel.User, development: true, suffix),
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);
        var host = IpcTestServer.Build(temp, suffix);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(timeout.Token));
        }
        finally
        {
            // 释放宿主会刷新异步日志
            host.Dispose();
        }

        var logFile = Assert.Single(Directory.GetFiles(Path.Combine(temp.Path, "logs"), "service-*.log"));
        var content = await File.ReadAllTextAsync(logFile, timeout.Token);
        // MEL 的 Critical 在 Serilog 中是 Fatal
        var critical = Assert.Single(content.Split('\n'), line => line.Contains("[FTL]", StringComparison.Ordinal));
        Assert.Contains("already exists", critical, StringComparison.Ordinal);
        Assert.Contains($"\"Id\":{LogEventIds.AuthAnomaly},", critical, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PipeServer_ConnectionLimitReached_NewConnectionWaitsUntilSlotIsFree()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token, configureOptions: o => o with { UserMaxConnections = 2 });
        // 前两个连接用正常超时：服务端要在识别完上一个调用方之后才创建下一个管道实例，CI 负载高时可能超过几百毫秒。
        // 只有预期失败的第三个连接用短超时
        var normal = server.ClientOptions() with { ConnectTimeout = TimeSpan.FromSeconds(10) };
        var quick = server.ClientOptions() with { ConnectTimeout = TimeSpan.FromMilliseconds(500) };
        await using var first = await BulwarkClient.ConnectAsync(normal, timeout.Token);
        await using var second = await BulwarkClient.ConnectAsync(normal, timeout.Token);
        // 确认两个连接都已被服务端接受并完成识别，之后服务端才会因达到上限而停止创建新实例
        _ = await second.User.WhoAmIAsync(timeout.Token);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => BulwarkClient.ConnectAsync(quick, timeout.Token));
        Assert.Equal(Contracts.RpcErrorCodes.ServiceUnavailable, ex.Code);

        // 已有连接仍然可用，释放一个之后新连接成功
        _ = await first.User.WhoAmIAsync(timeout.Token);
        await first.DisposeAsync();
        await using var third = await BulwarkClient.ConnectAsync(normal, timeout.Token);
        var caller = await third.User.WhoAmIAsync(timeout.Token);
        Assert.Equal("User", caller.Channel);
    }

    [Fact]
    public async Task PipeServer_HostStops_OpenConnectionsAreClosed()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        await using var connection = await server.ConnectAsync(PipeChannel.User, timeout.Token);
        _ = await connection.User.WhoAmIAsync(timeout.Token);

        await server.Host.StopAsync(timeout.Token);

        await connection.Completion.WaitAsync(TimeSpan.FromSeconds(10), timeout.Token);
    }
}
