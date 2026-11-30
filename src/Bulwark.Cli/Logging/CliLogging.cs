using System.Globalization;

using Microsoft.Extensions.Logging;

using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Bulwark.Cli.Logging;

/// <summary>Cli 的日志（ADR-0007 §3）：<c>%LOCALAPPDATA%\Bulwark\logs\cli-.log</c>，按天滚动，10 MB，保留 7 个。面向用户的输出不走日志。</summary>
internal sealed class CliLogging : IDisposable
{
    private const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    private const int LogRetainedFileCount = 7;

    // ADR-0007 §3 规定的文本格式
    private const string LogOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}";

    private readonly Serilog.Core.Logger _logger;
    private bool _disposed;

    private CliLogging(Serilog.Core.Logger logger)
    {
        _logger = logger;
        Factory = new SerilogLoggerFactory(logger, dispose: false);
    }

    public ILoggerFactory Factory { get; }

    public static CliLogging Create(string logDirectory)
    {
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Async(sink => sink.File(
                Path.Combine(logDirectory, "cli-.log"),
                outputTemplate: LogOutputTemplate,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: LogRetainedFileCount,
                formatProvider: CultureInfo.InvariantCulture))
            .CreateLogger();
        return new CliLogging(logger);
    }

    /// <summary>释放时刷新异步日志。</summary>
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
