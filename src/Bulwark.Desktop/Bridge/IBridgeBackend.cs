using Bulwark.Contracts;
using Bulwark.Desktop.Notifications;

namespace Bulwark.Desktop.Bridge;

/// <summary>桥接器能调用的后端能力。生产实现基于 ServiceConnectionManager；测试中用替身。</summary>
public interface IBridgeBackend
{
    ShellInfo GetShellInfo();

    IUserApi? UserApi { get; }

    /// <summary>经 UAC 启动 bulwark-cli 执行白名单中的管理员命令（ADR-0009 §5.2）。</summary>
    Task<AdminCommandResult> RunAdminCommandAsync(AdminCommandRequest request, CancellationToken cancellationToken);

    /// <summary>Desktop 本地设置，不经过服务（T1.13）。</summary>
    Task<DesktopPreferences> GetPreferencesAsync(CancellationToken cancellationToken);

    /// <summary>写入 Desktop 本地设置并返回写入后的值。</summary>
    Task<DesktopPreferences> SetPreferencesAsync(DesktopPreferences preferences, CancellationToken cancellationToken);
}
