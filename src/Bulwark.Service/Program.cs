using Bulwark.Service.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

IHost? host = null;
ILogger? logger = null;
try
{
    var builtHost = ServiceHost.CreateBuilder(args).Build();
    host = builtHost;
    logger = builtHost.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Bulwark.Service");
    ProcessErrorLogging.Register(logger, () => builtHost.Services.GetRequiredService<ILoggerFactory>().Dispose());

    await host.RunAsync();
}
catch (Exception ex)
{
    Environment.ExitCode = 1;
    if (logger is null)
    {
        // 宿主尚未构建成功，日志系统不可用
        await Console.Error.WriteLineAsync($"Bulwark service failed to start: {ex}");
    }
    else
    {
        ProcessErrorLogging.LogTerminated(logger, ex);
    }
}
finally
{
    // 释放宿主会刷新异步日志
    host?.Dispose();
}
