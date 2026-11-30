namespace Bulwark.Core.Safety;

public interface IMutationStore
{
    Task<long> InsertPendingAsync(MutationRecord record, CancellationToken cancellationToken);

    Task MarkAppliedAsync(long id, DateTimeOffset appliedAt, CancellationToken cancellationToken);

    Task MarkFailedAsync(long id, string errorMessage, CancellationToken cancellationToken);

    /// <summary>执行被取消、无法确定是否已改动：Pending → Unknown，使本次运行中的紧急开关也能撤销它（T0.11 O2）。</summary>
    Task MarkUnknownAsync(long id, CancellationToken cancellationToken);

    Task MarkRevertedAsync(long id, DateTimeOffset revertedAt, CancellationToken cancellationToken);

    Task MarkRevertFailedAsync(long id, string errorMessage, CancellationToken cancellationToken);

    Task<MutationRecord?> GetAsync(long id, CancellationToken cancellationToken);

    /// <summary>状态为 Applied 或 Unknown、且 Undo 不为 null 的记录，按 id 倒序。</summary>
    Task<IReadOnlyList<MutationRecord>> GetRevertibleAsync(CancellationToken cancellationToken);

    /// <summary>启动时调用：Pending → Unknown，返回受影响行数。</summary>
    Task<int> MarkPendingAsUnknownAsync(CancellationToken cancellationToken);

    /// <summary>键集分页：只返回 id 小于 beforeId 的记录，按 id 倒序；limit 小于 1 抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    Task<IReadOnlyList<MutationRecord>> QueryAsync(long? beforeId, int limit, CancellationToken cancellationToken);
}
