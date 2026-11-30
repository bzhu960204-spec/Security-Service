namespace Bulwark.Core.Safety;

/// <summary>一次改动系统状态的操作。只能通过 <see cref="IMutationGate"/> 执行（ADR-0004 §3）。</summary>
public interface ISystemMutation
{
    FeatureId Feature { get; }

    MutationKind Kind { get; }

    /// <summary>被改动的对象，例如注册表路径、进程映像路径。</summary>
    string Subject { get; }

    /// <summary>人类可读的中文描述，例如“删除启动项 HKCU\...\Run\Foo”。</summary>
    string Description { get; }

    /// <summary>
    /// 在执行前捕获撤销所需信息。返回 null 表示本质上不可撤销，只允许 Intercept / Operate 类，
    /// 且必须在任务卡中注明并经 Opus 同意。Remediate 类必须返回非 null。
    /// </summary>
    Task<UndoRecord?> CaptureUndoAsync(CancellationToken cancellationToken);

    /// <summary>真正改动系统。只能由 MutationGate 调用。</summary>
    Task ApplyAsync(CancellationToken cancellationToken);
}
