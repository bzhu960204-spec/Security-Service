using Bulwark.Core.Events;

namespace Bulwark.Service.Tests.Events;

internal sealed class RecordingEventStore : IEventStore
{
    private readonly Lock _sync = new();
    private readonly List<IReadOnlyList<SecurityEvent>> _batches = [];

    /// <summary>为 true 时下一次 AppendAsync 抛出异常（只影响一次）。</summary>
    public bool FailNextAppend { get; set; }

    public IReadOnlyList<IReadOnlyList<SecurityEvent>> Batches
    {
        get
        {
            lock (_sync)
            {
                return [.. _batches];
            }
        }
    }

    public int EventCount => Batches.Sum(b => b.Count);

    public Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (FailNextAppend)
            {
                FailNextAppend = false;
                throw new IOException("database unavailable");
            }

            _batches.Add([.. events]);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SecurityEvent>>([.. Batches.SelectMany(b => b)]);

    public Task<EventCounts> CountAsync(DateTimeOffset from, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<long> PruneAsync(DateTimeOffset olderThan, long maxRows, IReadOnlyCollection<string> keepCategories, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<long> PruneCategoryAsync(string category, DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public static SecurityEvent Event(string summary, EventSeverity severity = EventSeverity.Info) => new()
    {
        OccurredAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
        Category = EventCategories.Compliance,
        Kind = EventKinds.ComplianceStatusChanged,
        Severity = severity,
        Outcome = EventOutcome.Observed,
        Summary = summary,
    };
}
