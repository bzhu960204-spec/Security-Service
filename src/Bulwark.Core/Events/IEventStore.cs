namespace Bulwark.Core.Events;

public interface IEventStore
{
    Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken);
}
