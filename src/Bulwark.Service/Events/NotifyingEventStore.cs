using Bulwark.Contracts;
using Bulwark.Core.Events;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Events;

/// <summary>
/// 依赖注入中的 <see cref="IEventStore"/>（ADR-0009 §2.1）：包装真实存储，<see cref="AppendAsync"/> 成功后发布
/// EventsAppended。因此缓冲发布和直接写入（审计、闸门）都会让界面刷新。其他方法直接转发。
/// </summary>
internal sealed class NotifyingEventStore(IEventStore inner, INotificationPublisher notifications) : IEventStore
{
    public async Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        await inner.AppendAsync(events, cancellationToken).ConfigureAwait(false);
        if (events.Count == 0)
        {
            return;
        }

        var max = events.Max(e => e.Severity);
        notifications.Publish(new ServerNotification
        {
            Topic = NotificationTopic.EventsAppended,
            MaxSeverity = EventContractMapper.ToContract(max),
        });
    }

    public Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken) =>
        inner.QueryAsync(query, cancellationToken);

    public Task<EventCounts> CountAsync(DateTimeOffset from, CancellationToken cancellationToken) =>
        inner.CountAsync(from, cancellationToken);

    public Task<long> PruneAsync(DateTimeOffset olderThan, long maxRows, IReadOnlyCollection<string> keepCategories, CancellationToken cancellationToken) =>
        inner.PruneAsync(olderThan, maxRows, keepCategories, cancellationToken);

    public Task<long> PruneCategoryAsync(string category, DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        inner.PruneCategoryAsync(category, olderThan, cancellationToken);
}
