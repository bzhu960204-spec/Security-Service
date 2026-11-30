using System.Diagnostics;

namespace Bulwark.Platform.Windows.Diagnostics;

public sealed class EventLogSourceManager : IEventLogSourceManager
{
    public Task<bool> SourceExistsAsync(string source, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(EventLog.SourceExists(source));
    }

    public Task CreateSourceAsync(string source, string logName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(logName);
        cancellationToken.ThrowIfCancellationRequested();
        EventLog.CreateEventSource(new EventSourceCreationData(source, logName));
        return Task.CompletedTask;
    }

    public Task DeleteSourceAsync(string source, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        cancellationToken.ThrowIfCancellationRequested();
        EventLog.DeleteEventSource(source);
        return Task.CompletedTask;
    }
}
