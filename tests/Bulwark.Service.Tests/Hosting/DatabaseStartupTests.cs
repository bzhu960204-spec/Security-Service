using Bulwark.Core.Events;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Hosting;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Ipc;
using Bulwark.Storage.Migrations;
using Bulwark.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bulwark.Service.Tests.Hosting;

public sealed class DatabaseStartupTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static IHost BuildHost(IAppPaths paths) =>
        ServiceHost.CreateBuilder(
            ["--environment", Environments.Development],
            builder =>
            {
                builder.Services.AddSingleton(paths);
                builder.Services.AddSingleton(new IpcOptions { PipeNameSuffixOverride = IpcTestServer.NewSuffix() });
            }).Build();

    private static AppPaths CreatePaths(TempDirectory temp) =>
        AppPaths.CreateForTest(ProcessRole.Service, temp.Path, temp.Path, Path.Combine(temp.Path, "config"));

    [Fact]
    public async Task Host_StartAndStop_WritesServiceStartedAndStoppedEvents()
    {
        using var temp = TempDirectory.Create();
        var paths = CreatePaths(temp);
        using var host = BuildHost(paths);
        var store = host.Services.GetRequiredService<IEventStore>();

        await host.StartAsync(Ct);
        var afterStart = await store.QueryAsync(new EventQuery { Category = EventCategories.System }, Ct);
        await host.StopAsync(Ct);
        var afterStop = await store.QueryAsync(new EventQuery { Category = EventCategories.System }, Ct);

        // 启动时还会写一条 safety.ceiling（T0.12），位于 service.started 之前
        Assert.Equal([EventKinds.ServiceStarted, EventKinds.SafetyCeiling], afterStart.Select(e => e.Kind));
        Assert.StartsWith("壁垒服务已启动（版本 ", afterStart[0].Summary, StringComparison.Ordinal);
        Assert.Equal([EventKinds.ServiceStopped, EventKinds.ServiceStarted, EventKinds.SafetyCeiling], afterStop.Select(e => e.Kind));
        Assert.True(File.Exists(paths.DatabasePath));
    }

    [Fact]
    public async Task Host_SecondStart_DoesNotMigrateAgainOrCreateBackup()
    {
        using var temp = TempDirectory.Create();
        var paths = CreatePaths(temp);
        using (var first = BuildHost(paths))
        {
            await first.StartAsync(Ct);
            await first.StopAsync(Ct);
        }

        using (var second = BuildHost(paths))
        {
            await second.StartAsync(Ct);
            await second.StopAsync(Ct);
        }

        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(paths.DatabasePath)!, "*.bak-v*"));
    }

    [Fact]
    public async Task Host_DatabaseNewerThanProgram_FailsToStart()
    {
        using var temp = TempDirectory.Create();
        var paths = CreatePaths(temp);
        using (var first = BuildHost(paths))
        {
            await first.StartAsync(Ct);
            await first.StopAsync(Ct);
        }

        await using (var connection = new SqliteConnection($"Data Source={paths.DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO schema_migrations (version, name, checksum, applied_at) VALUES (99, 'future', 'x', 0)";
            await command.ExecuteNonQueryAsync(Ct);
        }

        using var second = BuildHost(paths);

        await Assert.ThrowsAsync<MigrationException>(() => second.StartAsync(Ct));
    }
}
