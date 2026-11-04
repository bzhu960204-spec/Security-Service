using System.Globalization;

using System.IO;

using Microsoft.Extensions.Logging;

using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Bulwark.Desktop.Logging;

/// <summary>Desktop 的日志（ADR-0007 §3）：<c>%LOCALAPPDATA%\Bulwark\logs\desktop-.log</c>，按天滚动，10 MB，保留 7 个。</summary>
internal sealed class DesktopLogging : IDisposable
{
    private const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    private const int LogRetainedFileCount = 7;

    // ADR-0007 §3 规定的文本格式
    private const string LogOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}";

    private readonly Serilog.Core.Logger _logger;
    private bool _disposed;

    private DesktopLogging(Serilog.Core.Logger logger)
    {
        _logger = logger;
        Factory = new SerilogLoggerFactory(logger, dispose: false);
    }

    public ILoggerFactory Factory { get; }

    public static DesktopLogging Create(bool development, string logDirectory)
    {
        var logger = new LoggerConfiguration()
            .MinimumLevel.Is(development ? LogEventLevel.Debug : LogEventLevel.Information)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Async(sink => sink.File(
                Path.Combine(logDirectory, "desktop-.log"),
                outputTemplate: LogOutputTemplate,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: LogRetainedFileCount,
                formatProvider: CultureInfo.InvariantCulture))
            .CreateLogger();
        return new DesktopLogging(logger);
    }

    /// <summary>释放时刷新异步日志，保证退出前的最后几条也写入文件。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Factory.Dispose();
        _logger.Dispose();
    }
}
