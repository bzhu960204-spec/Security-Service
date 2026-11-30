using Bulwark.Core.Events;

namespace Bulwark.Core.Tests.Safety;

internal sealed class RecordingEventStore : IEventStore
{
    private readonly Lock _sync = new();
    private readonly List<SecurityEvent> _events = [];

    public IReadOnlyList<SecurityEvent> Events
    {
        get
        {
            lock (_sync)
            {
                return [.. _events];
            }
        }
    }

    public Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _events.AddRange(events);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SecurityEvent>>(Events);

    public Task<EventCounts> CountAsync(DateTimeOffset from, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<long> PruneAsync(DateTimeOffset olderThan, long maxRows, IReadOnlyCollection<string> keepCategories, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<long> PruneCategoryAsync(string category, DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
