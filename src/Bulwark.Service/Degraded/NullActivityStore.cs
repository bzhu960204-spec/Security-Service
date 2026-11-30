using Bulwark.Core.Activity;

namespace Bulwark.Service.Degraded;

/// <summary>降级模式：不保存行为日志，查询返回空。</summary>
internal sealed class NullActivityStore : IActivityStore
{
    public Task AppendAsync(IReadOnlyList<ProcessActivity> processes, IReadOnlyList<NetworkActivity> connections, long lastRecordId, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task<long?> GetLastRecordIdAsync(CancellationToken cancellationToken) => Task.FromResult<long?>(null);

    public Task<IReadOnlyList<ProcessActivity>> QueryProcessesAsync(ActivityFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProcessActivity>>([]);

    public Task<IReadOnlyList<NetworkActivity>> QueryConnectionsAsync(ActivityFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<NetworkActivity>>([]);
}
