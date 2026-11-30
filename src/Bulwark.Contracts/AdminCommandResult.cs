namespace Bulwark.Contracts;

/// <summary>只表示命令执行得如何；详细内容由界面重新查询（runas 无法重定向输出）。</summary>
public sealed record AdminCommandResult
{
    public required AdminCommandOutcome Outcome { get; init; }

    /// <summary>Cli 的退出码；未启动（取消、校验失败）时为 -1。</summary>
    public required int ExitCode { get; init; }
}
