namespace Bulwark.Desktop.Startup;

/// <summary>命令行：<c>--dev</c>（Development：Dev 管道、开发服务器、开发者工具）、<c>--minimized</c>（启动时只显示托盘）。</summary>
internal sealed record DesktopOptions(bool Development, bool StartMinimized)
{
    public const string ProductionOrigin = "https://bulwark-ui.example";
    public const string DevelopmentOrigin = "http://localhost:5173";

    public string AllowedOrigin => Development ? DevelopmentOrigin : ProductionOrigin;

    public string EnvironmentName => Development ? "Development" : "Production";

    public string SingleInstanceMutexName => Development ? @"Local\Bulwark.Desktop.Dev" : @"Local\Bulwark.Desktop";

    public string ActivateEventName => Development ? @"Local\Bulwark.Desktop.Activate.Dev" : @"Local\Bulwark.Desktop.Activate";

    public string WebViewDataFolderName => Development ? "WebView2Dev" : "WebView2";

    public static DesktopOptions Parse(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var development = false;
        var minimized = false;
        foreach (var arg in args)
        {
            if (string.Equals(arg, "--dev", StringComparison.OrdinalIgnoreCase))
            {
                development = true;
            }
            else if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
            {
                minimized = true;
            }
        }

        return new DesktopOptions(development, minimized);
    }
}
