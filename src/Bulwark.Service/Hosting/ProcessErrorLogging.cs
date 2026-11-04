using Bulwark.Core.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Hosting;

/// <summary>进程级兜底：未处理异常与未观察到的任务异常都记为 Critical。</summary>
internal static partial class ProcessErrorLogging
{
    public static void Register(ILogger logger, Action flush)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            OnUnhandledException(logger, e.ExceptionObject as Exception, e.IsTerminating, flush);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            LogUnobserved(logger, e.Exception);
    }

    // 进程即将终止时 finally 不会执行，必须在这里主动刷新异步日志
    internal static void OnUnhandledException(ILogger logger, Exception? exception, bool isTerminating, Action flush)
    {
        LogUnhandled(logger, exception, isTerminating);
        if (isTerminating)
        {
            flush();
        }
    }

    [LoggerMessage(EventId = LogEventIds.Fatal, Level = LogLevel.Critical, Message = "Unhandled exception (terminating: {IsTerminating})")]
    public static partial void LogUnhandled(ILogger logger, Exception? exception, bool isTerminating);

    [LoggerMessage(EventId = LogEventIds.Fatal, Level = LogLevel.Critical, Message = "Unobserved task exception")]
    public static partial void LogUnobserved(ILogger logger, Exception exception);

    [LoggerMessage(EventId = LogEventIds.Fatal, Level = LogLevel.Critical, Message = "Bulwark service terminated unexpectedly")]
    public static partial void LogTerminated(ILogger logger, Exception exception);
}
