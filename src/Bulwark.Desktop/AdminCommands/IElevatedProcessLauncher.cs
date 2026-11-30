namespace Bulwark.Desktop.AdminCommands;

/// <summary>以 runas 经 UAC 启动进程并等待退出（ADR-0003 §6）。</summary>
public interface IElevatedProcessLauncher
{
    /// <summary>
    /// 参数逐个传入，由 .NET 按 Windows 规则加引号。返回退出码。
    /// 用户在 UAC 中点了“否”时抛出 <see cref="OperationCanceledException"/>。
    /// </summary>
    Task<int> RunElevatedAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
