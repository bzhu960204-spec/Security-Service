using Bulwark.Core;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Hosting;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Hosting;

internal sealed partial class ServiceLifetimeLogger(
    ILogger<ServiceLifetimeLogger> logger,
    IHostEnvironment environment,
    IHostApplicationLifetime lifetime,
    IAppPaths paths) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        LogStarting(ProductInfo.Version, environment.EnvironmentName, paths.DataRoot);
        lifetime.ApplicationStopped.Register(LogStopped);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        LogStopping();
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = LogEventIds.ServiceStarted, Level = LogLevel.Information, Message = "Bulwark service {Version} starting in {Environment} mode, data root {DataRoot}")]
    private partial void LogStarting(string version, string environment, string dataRoot);

    [LoggerMessage(EventId = LogEventIds.ServiceStopped, Level = LogLevel.Information, Message = "Bulwark service stopping")]
    private partial void LogStopping();

    [LoggerMessage(EventId = LogEventIds.ServiceStopped, Level = LogLevel.Information, Message = "Bulwark service stopped")]
    private partial void LogStopped();
}
