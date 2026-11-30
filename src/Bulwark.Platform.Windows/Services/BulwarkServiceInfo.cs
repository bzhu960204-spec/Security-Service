namespace Bulwark.Platform.Windows.Services;

/// <summary>壁垒服务的安装常量。Ipc 中的 ServerIdentityVerifier 必须与此一致，由 Bulwark.Service.Tests 保证。</summary>
public static class BulwarkServiceInfo
{
    public const string ServiceName = "BulwarkService";
    public const string DisplayName = "Bulwark 壁垒安全服务";
    public const string Description = "壁垒（Bulwark）后台服务：系统安全状态监控与管控。";
    public const string ServiceExeName = "Bulwark.Service.exe";
    public const string DesktopExeName = "Bulwark.Desktop.exe";
    public const string CliExeName = "bulwark-cli.exe";
    public const string EventLogSource = "Bulwark";

    /// <summary>%ProgramFiles%\Bulwark</summary>
    public static string InstallDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Bulwark");
}
