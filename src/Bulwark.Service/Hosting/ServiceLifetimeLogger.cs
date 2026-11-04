using Bulwark.Core;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Hosting;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Hosting;

internal sealed partial class ServiceLifetimeLogger(
    ILogger<ServiceLifetimeLogger> logger,
    IHostEnvironment environment,
    IHostApplicationLifetime lifetime,
    IAppPaths paths,
    IEventStore eventStore,
    TimeProvider timeProvider) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        LogStarting(ProductInfo.Version, environment.EnvironmentName, paths.DataRoot);
        lifetime.ApplicationStopped.Register(LogStopped);
        await RecordAsync(EventKinds.ServiceStarted, $"壁垒服务已启动（版本 {ProductInfo.Version}）", cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        LogStopping();
        await RecordAsync(EventKinds.ServiceStopped, "壁垒服务已停止", cancellationToken);
    }

    // 写事件失败只记录 Error，不能影响服务的启动与停止
    private async Task RecordAsync(string kind, string summary, CancellationToken cancellationToken)
    {
        try
        {
            await eventStore.AppendAsync(
                [
                    new SecurityEvent
                    {
                        OccurredAt = timeProvider.GetUtcNow(),
                        Category = EventCategories.System,
                        Kind = kind,
                        Severity = EventSeverity.Info,
                        Outcome = EventOutcome.Observed,
                        Summary = summary,
                    },
                ],
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogEventWriteFailed(ex, kind);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write {Kind} event")]
    private partial void LogEventWriteFailed(Exception exception, string kind);

    [LoggerMessage(EventId = LogEventIds.ServiceStarted, Level = LogLevel.Information, Message = "Bulwark service {Version} starting in {Environment} mode, data root {DataRoot}")]
    private partial void LogStarting(string version, string environment, string dataRoot);

    [LoggerMessage(EventId = LogEventIds.ServiceStopped, Level = LogLevel.Information, Message = "Bulwark service stopping")]
    private partial void LogStopping();

    [LoggerMessage(EventId = LogEventIds.ServiceStopped, Level = LogLevel.Information, Message = "Bulwark service stopped")]
    private partial void LogStopped();
}
