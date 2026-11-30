namespace Bulwark.Core.Safety;

/// <summary>所有系统改动的唯一入口（ADR-0004 §3）。除取消外不抛出异常。</summary>
public interface IMutationGate
{
    Task<MutationOutcome> ExecuteAsync(ISystemMutation mutation, MutationContext context, CancellationToken cancellationToken);

    /// <summary>撤销壁垒之前做过的改动（ADR-0004 §4）。不经过有效模式判断。</summary>
    Task<MutationOutcome> RevertAsync(long mutationRecordId, MutationContext context, CancellationToken cancellationToken);

    /// <summary>
    /// 等待正在执行的改动结束，本身不做任何改动。紧急开关在把上限降为 Off 之后、读取可撤销记录之前调用：
    /// 返回之后不会再有改动处于 Pending 状态，之后进入闸门的调用读到的都是 Disabled（ADR-0004 §4）。
    /// </summary>
    Task WaitForIdleAsync(CancellationToken cancellationToken);
}
