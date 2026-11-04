using Bulwark.Core.Diagnostics;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Hosting;

/// <summary>在任何其他组件使用数据库之前运行迁移；失败则让宿主启动失败（ADR-0006 §4）。</summary>
internal sealed partial class DatabaseInitializer(MigrationRunner runner, ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await runner.RunAsync(cancellationToken);
            LogMigrated(result.FromVersion, result.ToVersion);
        }
        catch (MigrationException ex)
        {
            LogMigrationFailed(ex);
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema version {FromVersion} -> {ToVersion}")]
    private partial void LogMigrated(int fromVersion, int toVersion);

    [LoggerMessage(EventId = LogEventIds.Fatal, Level = LogLevel.Critical, Message = "Database migration failed; refusing to start")]
    private partial void LogMigrationFailed(Exception exception);
}
