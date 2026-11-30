using Bulwark.Contracts;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Tests.Ipc;

internal sealed class RecordingNotificationPublisher : INotificationPublisher
{
    private readonly Lock _sync = new();
    private readonly List<ServerNotification> _published = [];

    public IReadOnlyList<ServerNotification> Published
    {
        get
        {
            lock (_sync)
            {
                return [.. _published];
            }
        }
    }

    public void Publish(ServerNotification notification)
    {
        lock (_sync)
        {
            _published.Add(notification);
        }
    }
}
