using Bulwark.Core.Events;

namespace Bulwark.Service.Degraded;

/// <summary>降级模式（数据根不受信任，ADR-0005 §2）：写入丢弃，查询为空。</summary>
internal sealed class NullEventStore : IEventStore
{
    public Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SecurityEvent>>([]);
}
