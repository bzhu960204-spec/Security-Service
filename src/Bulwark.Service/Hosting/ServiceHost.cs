using System.Globalization;

using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Service.Ipc;
using Bulwark.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

using Serilog;
using Serilog.Events;

namespace Bulwark.Service.Hosting;

internal static class ServiceHost
{
    public const string ServiceName = "BulwarkService";

    private const long LogFileSizeLimitBytes = 20 * 1024 * 1024;
    private const int LogRetainedFileCount = 14;

    // ADR-0007 §3 规定的文本格式，文件和控制台共用
    private const string LogOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}";

    public static HostApplicationBuilder CreateBuilder(string[] args, Action<HostApplicationBuilder>? configure = null)
    {
        // 作为服务运行时工作目录是 System32，必须显式指定内容根，才能读到 appsettings.json
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Services.AddWindowsService(options => options.ServiceName = ServiceName);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IAppPaths>(
            AppPaths.Create(ProcessRole.Service, builder.Environment.IsDevelopment()));
        builder.Services.AddBulwarkStorage();
        // 必须注册在其他 hosted service 之前：迁移完成后才允许使用数据库
        builder.Services.AddHostedService<DatabaseInitializer>();
        builder.Services.AddHostedService<ServiceLifetimeLogger>();
        builder.Services.AddBulwarkIpc();

        configure?.Invoke(builder);

        var isDevelopment = builder.Environment.IsDevelopment();
        var configuration = builder.Configuration;
        builder.Services.AddSerilog(
            (services, loggerConfiguration) =>
            {
                var paths = services.GetRequiredService<IAppPaths>();
                ConfigureSerilog(loggerConfiguration, configuration, paths, isDevelopment);
            },
            preserveStaticLogger: true);

        return builder;
    }

    private static void ConfigureSerilog(
        LoggerConfiguration loggerConfiguration,
        IConfiguration configuration,
        IAppPaths paths,
        bool isDevelopment)
    {
        var isWindowsService = WindowsServiceHelpers.IsWindowsService();

        loggerConfiguration
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .WriteTo.Async(sink => sink.File(
                Path.Combine(paths.LogDirectory, "service-.log"),
                outputTemplate: LogOutputTemplate,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: LogRetainedFileCount,
                formatProvider: CultureInfo.InvariantCulture));

        if (!isWindowsService)
        {
            loggerConfiguration.WriteTo.Console(
                outputTemplate: LogOutputTemplate,
                formatProvider: CultureInfo.InvariantCulture);
        }

        if (isWindowsService && !isDevelopment)
        {
            loggerConfiguration.WriteTo.EventLog(
                source: "Bulwark",
                logName: "Application",
                manageEventSource: false,
                restrictedToMinimumLevel: LogEventLevel.Warning,
                formatProvider: CultureInfo.InvariantCulture);
        }
    }
}
