using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

/// <summary>与 SqliteMutationStore 规则相同的内存实现，供闸门和紧急开关测试使用。</summary>
internal sealed class InMemoryMutationStore : IMutationStore
{
    private readonly Lock _sync = new();
    private readonly List<MutationRecord> _records = [];

    public IReadOnlyList<MutationRecord> Records
    {
        get
        {
            lock (_sync)
            {
                return [.. _records];
            }
        }
    }

    public long Add(MutationRecord record)
    {
        lock (_sync)
        {
            var id = _records.Count + 1L;
            _records.Add(record with { Id = id });
            return id;
        }
    }

    public Task<long> InsertPendingAsync(MutationRecord record, CancellationToken cancellationToken) =>
        Task.FromResult(Add(record with { Status = MutationStatus.Pending }));

    public Task MarkAppliedAsync(long id, DateTimeOffset appliedAt, CancellationToken cancellationToken) =>
        Update(id, r => r with { Status = MutationStatus.Applied, AppliedAt = appliedAt });

    public Task MarkFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) =>
        Update(id, r => r with { Status = MutationStatus.Failed, Error = errorMessage });

    public Task MarkUnknownAsync(long id, CancellationToken cancellationToken) =>
        Update(id, r => r with { Status = MutationStatus.Unknown });

    public Task MarkRevertedAsync(long id, DateTimeOffset revertedAt, CancellationToken cancellationToken) =>
        Update(id, r => r with { Status = MutationStatus.Reverted, RevertedAt = revertedAt });

    public Task MarkRevertFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) =>
        Update(id, r => r with { Status = MutationStatus.RevertFailed, Error = errorMessage });

    public Task<MutationRecord?> GetAsync(long id, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            return Task.FromResult(_records.FirstOrDefault(r => r.Id == id));
        }
    }

    public Task<IReadOnlyList<MutationRecord>> GetRevertibleAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            IReadOnlyList<MutationRecord> result = _records
                .Where(r => r.Status is MutationStatus.Applied or MutationStatus.Unknown && r.Undo is not null)
                .OrderByDescending(r => r.Id)
                .ToList();
            return Task.FromResult(result);
        }
    }

    public Task<int> MarkPendingAsUnknownAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var count = 0;
            for (var i = 0; i < _records.Count; i++)
            {
                if (_records[i].Status == MutationStatus.Pending)
                {
                    _records[i] = _records[i] with { Status = MutationStatus.Unknown };
                    count++;
                }
            }

            return Task.FromResult(count);
        }
    }

    public Task<IReadOnlyList<MutationRecord>> QueryAsync(long? beforeId, int limit, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            IReadOnlyList<MutationRecord> result = _records
                .Where(r => beforeId is null || r.Id < beforeId)
                .OrderByDescending(r => r.Id)
                .Take(limit)
                .ToList();
            return Task.FromResult(result);
        }
    }

    private Task Update(long id, Func<MutationRecord, MutationRecord> change)
    {
        lock (_sync)
        {
            var index = _records.FindIndex(r => r.Id == id);
            if (index < 0)
            {
                throw new InvalidOperationException("Mutation record not found.");
            }

            _records[index] = change(_records[index]);
            return Task.CompletedTask;
        }
    }
}
