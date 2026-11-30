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
}
