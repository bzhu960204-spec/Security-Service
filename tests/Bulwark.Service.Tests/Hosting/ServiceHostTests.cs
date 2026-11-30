using Bulwark.Core;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Hosting;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Tests.Hosting;

public sealed class ServiceHostTests
{
    [Fact]
    public async Task Host_DevelopmentWithTempDataRoot_StartsAndStopsWithinFiveSeconds()
    {
        using var temp = TempDirectory.Create();
        var paths = AppPaths.CreateForTest(
            ProcessRole.Service,
            temp.Path,
            temp.Path,
            Path.Combine(temp.Path, "config"));

        using (var host = ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton<IAppPaths>(paths);
                builder.Services.AddSingleton(new IpcOptions { PipeNameSuffixOverride = IpcTestServer.NewSuffix() });
            }).Build())
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await host.StartAsync(timeout.Token);
            await host.StopAsync(timeout.Token);
        }

        // 释放宿主后异步日志已刷新
        var logFile = Assert.Single(Directory.GetFiles(paths.LogDirectory, "service-*.log"));
        var content = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
        Assert.Contains($"Bulwark service {ProductInfo.Version} starting in Development mode", content, StringComparison.Ordinal);
        Assert.Contains("Bulwark service stopped", content, StringComparison.Ordinal);
        Assert.Contains("[INF] Bulwark.Service.Hosting.ServiceLifetimeLogger", content, StringComparison.Ordinal);
        // M0 没有任何功能：功能宿主启动，但不启动任何运行体（T1.18 验收）
        Assert.Contains("FeatureSupervisor started: 0 feature(s), 0 with a runner", content, StringComparison.Ordinal);
        Assert.DoesNotContain("Starting feature", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_OnlyLoggerFactoryDisposed_FlushesAsyncLogToFile()
    {
        using var temp = TempDirectory.Create();
        var paths = AppPaths.CreateForTest(
            ProcessRole.Service,
            temp.Path,
            temp.Path,
            Path.Combine(temp.Path, "config"));

        using var host = ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton<IAppPaths>(paths);
                builder.Services.AddSingleton(new IpcOptions { PipeNameSuffixOverride = IpcTestServer.NewSuffix() });
            }).Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await host.StartAsync(timeout.Token);

        var loggerFactory = host.Services.GetRequiredService<ILoggerFactory>();
        loggerFactory.CreateLogger("Bulwark.Service.Tests")
            .Log(LogLevel.Critical, default, "flush marker entry", null, (state, _) => state);
        loggerFactory.Dispose();

        var logFile = Assert.Single(Directory.GetFiles(paths.LogDirectory, "service-*.log"));
        await using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("flush marker entry", content, StringComparison.Ordinal);
    }
}
