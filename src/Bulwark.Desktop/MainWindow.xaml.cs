using System.ComponentModel;
using System.IO;
using System.Windows;

using Bulwark.Desktop.Bridge;
using Bulwark.Desktop.Services;
using Bulwark.Desktop.Startup;

using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Bulwark.Desktop;

/// <summary>承载 WebView2 的主窗口。关闭按钮只隐藏窗口，真正退出由托盘菜单触发（ADR-0008 §8）。</summary>
public sealed partial class MainWindow : Window
{
    private const string VirtualHostName = "bulwark-ui.example";
    private const string DevelopmentUrl = DesktopOptions.DevelopmentOrigin + "/";
    private const string MissingUiHtml =
        "<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"></head>"
        + "<body style=\"font-family:'Microsoft YaHei UI',sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0\">"
        + "<p>界面文件缺失，请重新安装</p></body></html>";

    private readonly DesktopOptions _options;
    private readonly BridgeDispatcher _dispatcher;
    private readonly ServiceConnectionManager _connection;
    private readonly ILogger<MainWindow> _logger;
    private readonly Uri _appOrigin;

    private WebView2? _webView;
    private bool _allowDataNavigation;
    private bool _exiting;
    private bool _pageLoaded;
    private string? _pendingRoute;

    internal MainWindow(
        DesktopOptions options,
        BridgeDispatcher dispatcher,
        ServiceConnectionManager connection,
        ILogger<MainWindow> logger)
    {
        _options = options;
        _dispatcher = dispatcher;
        _connection = connection;
        _logger = logger;
        _appOrigin = new Uri(options.AllowedOrigin);

        InitializeComponent();
        Loaded += OnLoaded;
        _connection.ConnectionChanged += OnConnectionChanged;
        _connection.ServerNotificationReceived += OnServerNotificationReceived;
    }

    /// <summary>应用退出时调用，之后关闭窗口不再被拦截为“隐藏”。</summary>
    internal void CloseForExit()
    {
        _exiting = true;
        Close();
    }

    /// <summary>
    /// 让网页跳转到应用内路由（点击系统通知后打开事件页面，T1.13）。必须在 UI 线程上调用。
    /// 页面尚未加载时记下路由：尚未导航则直接导航到该路由，否则在加载完成后发送 shell.navigate。
    /// </summary>
    internal void NavigateTo(string route)
    {
        var message = _dispatcher.CreateNavigateEvent(route);
        if (_pageLoaded)
        {
            PostToPage(message);
            return;
        }

        _pendingRoute = route;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _connection.ConnectionChanged -= OnConnectionChanged;
        _connection.ServerNotificationReceived -= OnServerNotificationReceived;
        _webView?.Dispose();
        base.OnClosed(e);
    }

    // WPF 事件处理器：必须捕获所有异常
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        try
        {
            await InitializeWebViewAsync();
        }
        catch (Exception ex)
        {
            LogInitializationFailed(ex);
            MessageBox.Show(this, "界面初始化失败，详情见日志。", "壁垒", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task InitializeWebViewAsync()
    {
        var userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Bulwark",
            _options.WebViewDataFolderName);

        var webView = new WebView2
        {
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = userDataFolder },
        };
        _webView = webView;
        Root.Children.Add(webView);

        await webView.EnsureCoreWebView2Async();
        var core = webView.CoreWebView2;
        ConfigureSettings(core.Settings);

        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += (_, args) => args.Handled = true;
        core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, args) => args.Cancel = true;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationCompleted += (_, _) => OnPageLoaded();

        Navigate(core);
    }

    // ADR-0008 §5：Host Objects 永远关闭；Production 关闭开发者工具、右键菜单和浏览器快捷键
    private void ConfigureSettings(CoreWebView2Settings settings)
    {
        settings.AreDevToolsEnabled = _options.Development;
        settings.AreDefaultContextMenusEnabled = _options.Development;
        settings.AreBrowserAcceleratorKeysEnabled = _options.Development;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = true;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
    }

    private void Navigate(CoreWebView2 core)
    {
        // 哈希路由（ADR-0008 §1）：有待跳转的路由时直接导航到它
        var fragment = _pendingRoute is { } route ? "#" + route : string.Empty;
        _pendingRoute = null;

        if (_options.Development)
        {
            core.Navigate(DevelopmentUrl + fragment);
            return;
        }

        var uiDirectory = Path.Combine(AppContext.BaseDirectory, "ui");
        if (!File.Exists(Path.Combine(uiDirectory, "index.html")))
        {
            _allowDataNavigation = true;
            core.NavigateToString(MissingUiHtml);
            return;
        }

        core.SetVirtualHostNameToFolderMapping(VirtualHostName, uiDirectory, CoreWebView2HostResourceAccessKind.Deny);
        core.Navigate($"{DesktopOptions.ProductionOrigin}/index.html{fragment}");
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (OriginMatcher.Matches(_appOrigin, e.Uri))
        {
            return;
        }

        // 只有“界面文件缺失”提示页允许使用 data: 地址
        if (_allowDataNavigation && e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            _allowDataNavigation = false;
            return;
        }

        e.Cancel = true;
        LogBlockedNavigation();
    }

    // WebView2 事件处理器：必须捕获所有异常
    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var response = await _dispatcher.HandleAsync(e.Source, e.WebMessageAsJson, CancellationToken.None);
            if (response is not null)
            {
                PostToPage(response);
            }
        }
        catch (Exception ex)
        {
            LogMessageHandlingFailed(ex);
        }
    }

    private void OnConnectionChanged(object? sender, ConnectionChangedEventArgs e) =>
        Dispatcher.InvokeAsync(() => PostConnectionEvent(e.Connected, e.Reason));

    // 推送在 RPC 线程上到达；转到 UI 线程后再发给网页（ADR-0008 §4）
    private void OnServerNotificationReceived(object? sender, ServerNotificationEventArgs e) =>
        Dispatcher.InvokeAsync(() => PostToPage(_dispatcher.CreateServerNotificationEvent(e.Notification)));

    // 页面加载完成时补发一次当前状态，避免错过加载前已经发生的变化
    private void OnPageLoaded()
    {
        _pageLoaded = true;
        PushConnectionState();
        if (_pendingRoute is { } route)
        {
            _pendingRoute = null;
            PostToPage(_dispatcher.CreateNavigateEvent(route));
        }
    }

    private void PushConnectionState() =>
        PostConnectionEvent(_connection.IsConnected, _connection.DisconnectReason);

    private void PostConnectionEvent(bool connected, string? reason) =>
        PostToPage(_dispatcher.CreateEvent("connection.changed", new ConnectionChangedPayload(connected, reason)));

    // PostWebMessageAsJson 必须在 UI 线程上调用
    private void PostToPage(string json)
    {
        var core = _webView?.CoreWebView2;
        if (core is not null && !_exiting)
        {
            core.PostWebMessageAsJson(json);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to initialize the WebView2 control")]
    private partial void LogInitializationFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Blocked a navigation outside the application origin")]
    private partial void LogBlockedNavigation();

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to handle a web message")]
    private partial void LogMessageHandlingFailed(Exception exception);

    private sealed record ConnectionChangedPayload(bool Connected, string? Reason);
}
