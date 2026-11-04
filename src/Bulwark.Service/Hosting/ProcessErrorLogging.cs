using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Hosting;

/// <summary>进程级兜底：未处理异常与未观察到的任务异常都记为 Critical。</summary>
internal static partial class ProcessErrorLogging
{
    public static void Register(ILogger logger)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogUnhandled(logger, e.ExceptionObject as Exception, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            LogUnobserved(logger, e.Exception);
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception (terminating: {IsTerminating})")]
    public static partial void LogUnhandled(ILogger logger, Exception? exception, bool isTerminating);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unobserved task exception")]
    public static partial void LogUnobserved(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Bulwark service terminated unexpectedly")]
    public static partial void LogTerminated(ILogger logger, Exception exception);
}
