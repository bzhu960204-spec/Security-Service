using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Platform.Windows.Services;

namespace Bulwark.Cli.Installation;

/// <summary>安装涉及的位置。测试中替换为临时路径。</summary>
/// <param name="InstallDirectory">程序文件目录：%ProgramFiles%\Bulwark</param>
/// <param name="DataRoot">服务数据根目录：%ProgramData%\Bulwark</param>
/// <param name="CliDirectory">当前 bulwark-cli.exe 所在目录</param>
internal sealed record InstallLayout(string InstallDirectory, string DataRoot, string CliDirectory)
{
    public static InstallLayout ForCurrentMachine() => new(
        BulwarkServiceInfo.InstallDirectory,
        AppPaths.Create(ProcessRole.Service, isDevelopment: false).DataRoot,
        AppContext.BaseDirectory);

    /// <summary>Cli 是否正从安装目录（或其子目录）运行。</summary>
    public bool IsCliInsideInstallDirectory()
    {
        var install = Path.TrimEndingDirectorySeparator(Path.GetFullPath(InstallDirectory)) + Path.DirectorySeparatorChar;
        var cli = Path.TrimEndingDirectorySeparator(Path.GetFullPath(CliDirectory)) + Path.DirectorySeparatorChar;
        return cli.StartsWith(install, StringComparison.OrdinalIgnoreCase);
    }
}
