using Bulwark.Core.Safety;

namespace Bulwark.Service.Degraded;

/// <summary>降级模式：上限为 Off，闸门不会执行任何改动；没有可撤销的记录。</summary>
internal sealed class NullMutationStore : IMutationStore
{
    public Task<long> InsertPendingAsync(MutationRecord record, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Mutations cannot be recorded in degraded mode.");

    public Task MarkAppliedAsync(long id, DateTimeOffset appliedAt, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MarkFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MarkUnknownAsync(long id, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MarkRevertedAsync(long id, DateTimeOffset revertedAt, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MarkRevertFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<MutationRecord?> GetAsync(long id, CancellationToken cancellationToken) => Task.FromResult<MutationRecord?>(null);

    public Task<IReadOnlyList<MutationRecord>> GetRevertibleAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MutationRecord>>([]);

    public Task<int> MarkPendingAsUnknownAsync(CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<IReadOnlyList<MutationRecord>> QueryAsync(long? beforeId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MutationRecord>>([]);
}
