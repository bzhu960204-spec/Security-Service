namespace Bulwark.Core.Safety;

/// <summary>所有系统改动的唯一入口（ADR-0004 §3）。除取消外不抛出异常。</summary>
public interface IMutationGate
{
    Task<MutationOutcome> ExecuteAsync(ISystemMutation mutation, MutationContext context, CancellationToken cancellationToken);

    /// <summary>撤销壁垒之前做过的改动（ADR-0004 §4）。不经过有效模式判断。</summary>
    Task<MutationOutcome> RevertAsync(long mutationRecordId, MutationContext context, CancellationToken cancellationToken);
}
