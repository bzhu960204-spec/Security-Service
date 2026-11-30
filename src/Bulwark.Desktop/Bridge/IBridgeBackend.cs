using Bulwark.Contracts;

namespace Bulwark.Desktop.Bridge;

/// <summary>桥接器能调用的后端能力。生产实现基于 ServiceConnectionManager；测试中用替身。</summary>
public interface IBridgeBackend
{
    ShellInfo GetShellInfo();

    IUserApi? UserApi { get; }

    /// <summary>经 UAC 启动 bulwark-cli 执行白名单中的管理员命令（ADR-0009 §5.2）。</summary>
    Task<AdminCommandResult> RunAdminCommandAsync(AdminCommandRequest request, CancellationToken cancellationToken);
}
