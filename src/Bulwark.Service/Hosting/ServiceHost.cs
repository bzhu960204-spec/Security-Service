using System.Globalization;

using Bulwark.Core.Activity;
using Bulwark.Core.Events;
using Bulwark.Core.Hosting;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Platform.Windows.Safety;
using Bulwark.Platform.Windows.Services;
using Bulwark.Service.Activity;
using Bulwark.Service.Autostart;
using Bulwark.Service.Boot;
using Bulwark.Service.Compliance;
using Bulwark.Service.Defender;
using Bulwark.Service.Degraded;
using Bulwark.Service.Events;
using Bulwark.Service.Features;
using Bulwark.Service.Ipc;
using Bulwark.Service.Safety;
using Bulwark.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

using Serilog;
using Serilog.Events;

namespace Bulwark.Service.Hosting;

internal static class ServiceHost
{
    public const string ServiceName = BulwarkServiceInfo.ServiceName;

    // SCM 的停止请求须在 30 秒内完成（T0.10）；留出余量给日志刷新
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(20);

    private const long LogFileSizeLimitBytes = 20 * 1024 * 1024;
    private const int LogRetainedFileCount = 14;

    // ADR-0007 §3 规定的文本格式，文件和控制台共用
    private const string LogOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}";

    /// <param name="dataRootOverride">测试用：直接指定数据根检查结果。为 null 时 Production 检查 %ProgramData%\Bulwark，Development 不检查。</param>
    public static HostApplicationBuilder CreateBuilder(
        string[] args,
        Action<HostApplicationBuilder>? configure = null,
        DataRootStatus? dataRootOverride = null)
    {
        // 作为服务运行时工作目录是 System32，必须显式指定内容根，才能读到 appsettings.json
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        var isDevelopment = builder.Environment.IsDevelopment();
        var productionPaths = AppPaths.Create(ProcessRole.Service, isDevelopment);

        // 第 0 步（T0.12 §6）：在打开日志文件、数据库之前检查数据根；只读，不创建任何东西
        var dataRoot = dataRootOverride ?? (isDevelopment ? DataRootStatus.Trusted : CheckDataRoot(productionPaths.DataRoot));

        builder.Services.AddWindowsService(options => options.ServiceName = ServiceName);
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IAppPaths>(productionPaths);
        builder.Services.AddSingleton(dataRoot);
        if (dataRoot.Degraded)
        {
            // 降级模式（ADR-0005 §2）：不使用数据库，不注册迁移
            builder.Services.AddSingleton<IEventStore, NullEventStore>();
            builder.Services.AddSingleton<ISettingsStore, NullSettingsStore>();
            builder.Services.AddSingleton<IMutationStore, NullMutationStore>();
            builder.Services.AddSingleton<IActivityStore, NullActivityStore>();
        }
        else
        {
            builder.Services.AddBulwarkStorage();
            // 必须注册在其他 hosted service 之前：迁移完成后才允许使用数据库
            builder.Services.AddHostedService<DatabaseInitializer>();
        }

        AddSafety(builder.Services);
        // 启动顺序（hosted service 按注册顺序启动、逆序停止）：DatabaseInitializer → SafetyInitializer → 事件泵 → FeatureSupervisor → 其他 → IPC。
        // 事件泵在功能宿主之前注册，因此在所有运行体停止之后才排空退出，运行体停止过程中发布的事件不会丢失
        builder.Services.AddEventPipeline();
        builder.Services.AddFeatureHost();
        builder.Services.AddCompliance();
        builder.Services.AddDefender();
        builder.Services.AddAutostart();
        builder.Services.AddBoot();
        builder.Services.AddActivity();
        builder.Services.AddHostedService<ServiceLifetimeLogger>();
        builder.Services.AddBulwarkIpc();

        configure?.Invoke(builder);

        var configuration = builder.Configuration;
        builder.Services.AddSerilog(
            (services, loggerConfiguration) =>
            {
                var paths = services.GetRequiredService<IAppPaths>();
                ConfigureSerilog(loggerConfiguration, configuration, paths, isDevelopment, fileLog: !dataRoot.Degraded);
            },
            preserveStaticLogger: true);

        return builder;
    }

    private static DataRootStatus CheckDataRoot(string dataRoot)
    {
        var result = DataRootTrustCheck.Check(dataRoot);
        return result.IsTrusted ? DataRootStatus.Trusted : new DataRootStatus(true, result.Reason);
    }

    // SafetyInitializer 必须在数据库迁移之后、IPC 开始接受连接之前运行（hosted service 按注册顺序启动）
    private static void AddSafety(IServiceCollection services)
    {
        services.AddSingleton<SafetyRuntime>();
        services.AddSingleton<IEnvironmentReader, ProcessEnvironmentReader>();
        services.AddSingleton<IPanicFlagStore>(sp => new PanicFlag(sp.GetRequiredService<IAppPaths>().MachineConfigDirectory));
        services.AddSingleton<SafetyInputsCollector>();
        services.AddSingleton(sp => sp.GetRequiredService<SafetyRuntime>().State);
        services.AddSingleton(sp => sp.GetRequiredService<SafetyRuntime>().Modes);
        services.AddSingleton(sp => sp.GetRequiredService<SafetyRuntime>().Gate);
        services.AddHostedService<SafetyInitializer>();
    }

    private static void ConfigureSerilog(
        LoggerConfiguration loggerConfiguration,
        IConfiguration configuration,
        IAppPaths paths,
        bool isDevelopment,
        bool fileLog)
    {
        var isWindowsService = WindowsServiceHelpers.IsWindowsService();

        loggerConfiguration
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext();

        // 降级模式不写文件日志：数据根不受信任时，SYSTEM 在其中写文件可能被链接重定向（ADR-0007 §3）
        if (fileLog)
        {
            loggerConfiguration.WriteTo.Async(sink => sink.File(
                Path.Combine(paths.LogDirectory, "service-.log"),
                outputTemplate: LogOutputTemplate,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: LogRetainedFileCount,
                formatProvider: CultureInfo.InvariantCulture));
        }

        if (!isWindowsService)
        {
            loggerConfiguration.WriteTo.Console(
                outputTemplate: LogOutputTemplate,
                formatProvider: CultureInfo.InvariantCulture);
        }

        if (isWindowsService && !isDevelopment)
        {
            loggerConfiguration.WriteTo.EventLog(
                source: BulwarkServiceInfo.EventLogSource,
                logName: "Application",
                manageEventSource: false,
                restrictedToMinimumLevel: LogEventLevel.Warning,
                formatProvider: CultureInfo.InvariantCulture,
                eventIdProvider: new WhitelistedEventIdProvider());
        }
    }
}
