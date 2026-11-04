using Bulwark.Core.Hosting;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Hosting;
using Bulwark.Service.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bulwark.Service.Tests.Ipc;

/// <summary>在测试进程内以 Development 环境启动完整的服务宿主：独立临时目录、随机管道后缀。</summary>
internal sealed class IpcTestServer : IAsyncDisposable
{
    private readonly TempDirectory temp;

    private IpcTestServer(TempDirectory temp, IHost host, string suffix)
    {
        this.temp = temp;
        Host = host;
        Suffix = suffix;
    }

    public IHost Host { get; }

    public string Suffix { get; }

    public static async Task<IpcTestServer> StartAsync(
        CancellationToken cancellationToken,
        TimeProvider? timeProvider = null,
        Func<IpcOptions, IpcOptions>? configureOptions = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var temp = TempDirectory.Create();
        var suffix = NewSuffix();
        IHost? host = null;
        try
        {
            host = Build(temp, suffix, timeProvider, configureOptions, configureServices);
            await host.StartAsync(cancellationToken);
            return new IpcTestServer(temp, host, suffix);
        }
        catch
        {
            host?.Dispose();
            temp.Dispose();
            throw;
        }
    }

    /// <summary>构建但不启动，用于验证启动失败。</summary>
    public static IHost Build(
        TempDirectory temp,
        string suffix,
        TimeProvider? timeProvider = null,
        Func<IpcOptions, IpcOptions>? configureOptions = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var paths = AppPaths.CreateForTest(ProcessRole.Service, temp.Path, temp.Path, Path.Combine(temp.Path, "config"));
        var options = (configureOptions ?? (o => o))(new IpcOptions { PipeNameSuffixOverride = suffix });
        return ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton<IAppPaths>(paths);
                builder.Services.AddSingleton(options);
                if (timeProvider is not null)
                {
                    builder.Services.AddSingleton(timeProvider);
                }

                configureServices?.Invoke(builder.Services);
            }).Build();
    }

    public static string NewSuffix() => Guid.NewGuid().ToString("N");

    public BulwarkClientOptions ClientOptions(PipeChannel channel = PipeChannel.User) => new()
    {
        Channel = channel,
        Development = true,
        PipeNameSuffixOverride = Suffix,
    };

    public Task<IBulwarkConnection> ConnectAsync(PipeChannel channel, CancellationToken cancellationToken) =>
        BulwarkClient.ConnectAsync(ClientOptions(channel), cancellationToken);

    public async ValueTask DisposeAsync()
    {
        // 先停止宿主（取消所有连接），再释放
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        {
            await Host.StopAsync(timeout.Token);
        }

        Host.Dispose();
        temp.Dispose();
    }
}
