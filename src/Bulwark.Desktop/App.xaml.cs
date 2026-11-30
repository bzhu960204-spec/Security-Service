using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

using Bulwark.Desktop.AdminCommands;
using Bulwark.Desktop.Bridge;
using Bulwark.Desktop.Logging;
using Bulwark.Desktop.Notifications;
using Bulwark.Desktop.Services;
using Bulwark.Desktop.Startup;
using Bulwark.Desktop.Tray;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Web.WebView2.Core;

namespace Bulwark.Desktop;

public sealed partial class App : Application, IDisposable
{
    private const string WebView2DownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    private DesktopOptions _options = new(Development: false, StartMinimized: false);
    private DesktopLogging? _logging;
    private ILogger<App> _logger = NullLogger<App>.Instance;
    private SingleInstance? _singleInstance;
    private ServiceConnectionManager? _connection;
    private DesktopPreferencesStore? _preferences;
    private ToastNotifier? _notifier;
    private BridgeDispatcher? _dispatcher;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 关闭窗口只是隐藏到托盘，退出必须显式调用 Shutdown
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _options = DesktopOptions.Parse(e.Args);

        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Bulwark",
            "logs");
        _logging = DesktopLogging.Create(_options.Development, logDirectory);
        _logger = _logging.Factory.CreateLogger<App>();

        // ADR-0003 §7：不在管理员进程中运行网页内容
        if (ProcessElevation.IsElevated())
        {
            LogElevated();
            MessageBox.Show("壁垒界面不能以管理员身份运行，请以普通方式启动", "壁垒", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }

        _singleInstance = SingleInstance.TryAcquire(
            _options.SingleInstanceMutexName,
            _options.ActivateEventName,
            () => Dispatcher.InvokeAsync(ShowMainWindow),
            out var signaledExisting);
        if (_singleInstance is null)
        {
            LogAlreadyRunning(signaledExisting);
            Shutdown(0);
            return;
        }

        if (!IsWebViewRuntimeAvailable())
        {
            MessageBox.Show(
                $"未检测到 Microsoft Edge WebView2 运行时，壁垒界面无法显示。{Environment.NewLine}请从微软官方下载安装：{Environment.NewLine}{WebView2DownloadUrl}",
                "壁垒",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        RegisterExceptionHandlers();

        var factory = _logging.Factory;
        _connection = new ServiceConnectionManager(
            new BulwarkClientOptions { Channel = PipeChannel.User, Development = _options.Development },
            TimeProvider.System,
            factory.CreateLogger<ServiceConnectionManager>());
        var adminCommands = new AdminCommandService(
            new ElevatedProcessLauncher(),
            new WpfFolderPicker(Dispatcher, () => _window),
            _options.Development,
            factory.CreateLogger<AdminCommandService>());
        _preferences = new DesktopPreferencesStore(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bulwark", "desktop.json"),
            factory.CreateLogger<DesktopPreferencesStore>());
        var backend = new ServiceBridgeBackend(_connection, adminCommands, _preferences, DesktopVersion.Current, _options.EnvironmentName);
        _dispatcher = new BridgeDispatcher(
            new BridgeOptions(_options.AllowedOrigin),
            backend,
            factory.CreateLogger<BridgeDispatcher>());

        _tray = new TrayIcon();
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.ExitRequested += OnTrayExitRequested;
        _tray.NotificationClicked += (_, _) => ShowEventsPage();

        _notifier = new ToastNotifier(
            new TrayNotificationDisplay(Dispatcher, () => _tray),
            _preferences,
            TimeProvider.System,
            factory.CreateLogger<ToastNotifier>());
        _notifier.Attach(_connection);

        _connection.Start();
        LogStarted(_options.EnvironmentName, DesktopVersion.Current);

        if (!_options.StartMinimized)
        {
            ShowMainWindow();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    /// <summary>连接管理器在 <see cref="ExitAsync"/> 中异步释放；这里只释放必须在退出前清理的资源。</summary>
    public void Dispose()
    {
        _notifier?.Dispose();
        _tray?.Dispose();
        _preferences?.Dispose();
        _singleInstance?.Dispose();
        _logging?.Dispose();
    }

    // 点击系统通知：打开主窗口并跳转到事件页面（T1.13）
    private void ShowEventsPage()
    {
        ShowMainWindow();
        _window?.NavigateTo("/events");
    }

    private void ShowMainWindow()
    {
        if (_exiting || _dispatcher is null || _connection is null || _logging is null)
        {
            return;
        }

        _window ??= new MainWindow(_options, _dispatcher, _connection, _logging.Factory.CreateLogger<MainWindow>());
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    // 托盘事件处理器：必须捕获所有异常
    private async void OnTrayExitRequested(object? sender, EventArgs e)
    {
        try
        {
            await ExitAsync();
        }
        catch (Exception ex)
        {
            LogExitFailed(ex);
            Shutdown();
        }
    }

    private async Task ExitAsync()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;

        // 先移除托盘图标，避免进程退出后图标残留
        _tray?.Dispose();
        _tray = null;
        _window?.CloseForExit();
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        Shutdown();
    }

    private bool IsWebViewRuntimeAvailable()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            LogWebViewRuntimeMissing(ex);
            return false;
        }
        catch (COMException ex)
        {
            LogWebViewRuntimeMissing(ex);
            return false;
        }
    }

    // ADR-0006：Desktop 的全局异常处理边界
    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            LogUnhandled(args.Exception, "dispatcher");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                LogUnhandledFatal(exception, "AppDomain");
            }

            // 进程即将终止，释放日志以刷新异步写入
            _logging?.Dispose();
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogUnhandled(args.Exception, "task");
            args.SetObserved();
        };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bulwark Desktop {Version} started ({Environment})")]
    private partial void LogStarted(string environment, string version);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refusing to run elevated")]
    private partial void LogElevated();

    [LoggerMessage(Level = LogLevel.Information, Message = "Another instance is already running (activation signaled: {Signaled})")]
    private partial void LogAlreadyRunning(bool signaled);

    [LoggerMessage(Level = LogLevel.Error, Message = "The WebView2 runtime is not available")]
    private partial void LogWebViewRuntimeMissing(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception ({Source})")]
    private partial void LogUnhandled(Exception exception, string source);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Fatal unhandled exception ({Source})")]
    private partial void LogUnhandledFatal(Exception exception, string source);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to exit cleanly")]
    private partial void LogExitFailed(Exception exception);
}
