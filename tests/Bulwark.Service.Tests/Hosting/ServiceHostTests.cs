using Bulwark.Core;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Hosting;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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
            builder => builder.Services.AddSingleton<IAppPaths>(paths)).Build())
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
    }
}
