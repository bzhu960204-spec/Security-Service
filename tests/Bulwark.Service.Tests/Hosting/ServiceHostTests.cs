using Bulwark.Core;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Features;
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
            // .NET 10：BackgroundService 的 ExecuteAsync 整体在后台任务上运行，立即停止可能赶在功能宿主记录启动日志之前
            await host.Services.GetRequiredService<FeatureSupervisor>().Started.WaitAsync(timeout.Token);
            await host.StopAsync(timeout.Token);
        }

        // 释放宿主后异步日志已刷新
        var logFile = Assert.Single(Directory.GetFiles(paths.LogDirectory, "service-*.log"));
        var content = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
        Assert.Contains($"Bulwark service {ProductInfo.Version} starting in Development mode", content, StringComparison.Ordinal);
        Assert.Contains("Bulwark service stopped", content, StringComparison.Ordinal);
        Assert.Contains("[INF] Bulwark.Service.Hosting.ServiceLifetimeLogger", content, StringComparison.Ordinal);
        // 功能宿主启动：compliance.check（T1.20）、defender.monitor（T1.2）、activity.sysmon（T1.11）有运行体，defender.actions 没有
        Assert.Contains("FeatureSupervisor started: 4 feature(s), 3 with a runner", content, StringComparison.Ordinal);
    }

    // 评审 O1：托管服务逆序停止；事件泵必须在功能宿主之后停止，才能写入运行体停止过程中发布的事件
    [Fact]
    public void Host_HostedServiceOrder_EventPumpStartsBeforeFeatureSupervisor()
    {
        using var temp = TempDirectory.Create();
        var paths = AppPaths.CreateForTest(ProcessRole.Service, temp.Path, temp.Path, Path.Combine(temp.Path, "config"));
        using var host = ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton<IAppPaths>(paths);
                builder.Services.AddSingleton(new IpcOptions { PipeNameSuffixOverride = IpcTestServer.NewSuffix() });
            }).Build();

        var order = host.Services.GetServices<IHostedService>().Select(s => s.GetType().Name).ToList();
        var pump = order.IndexOf("EventPublisherPump");
        var supervisor = order.IndexOf("FeatureSupervisor");

        Assert.True(pump >= 0 && supervisor > pump, string.Join(", ", order));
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
