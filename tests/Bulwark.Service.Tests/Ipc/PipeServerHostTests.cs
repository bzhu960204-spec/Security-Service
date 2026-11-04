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
        var quick = server.ClientOptions() with { ConnectTimeout = TimeSpan.FromMilliseconds(500) };
        await using var first = await BulwarkClient.ConnectAsync(quick, timeout.Token);
        await using var second = await BulwarkClient.ConnectAsync(quick, timeout.Token);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => BulwarkClient.ConnectAsync(quick, timeout.Token));
        Assert.Equal(Contracts.RpcErrorCodes.ServiceUnavailable, ex.Code);

        // 已有连接仍然可用，释放一个之后新连接成功
        _ = await first.User.WhoAmIAsync(timeout.Token);
        await first.DisposeAsync();
        await using var third = await BulwarkClient.ConnectAsync(server.ClientOptions() with { ConnectTimeout = TimeSpan.FromSeconds(10) }, timeout.Token);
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
