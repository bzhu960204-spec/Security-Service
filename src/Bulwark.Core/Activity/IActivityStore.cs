namespace Bulwark.Core.Activity;

/// <summary>行为日志的存储（ADR-0012 §3）。活动数据不写入 events 表。</summary>
public interface IActivityStore
{
    /// <summary>一个事务中写入两类记录，并把 settings 中的 activity.sysmon.last_record_id 更新为 lastRecordId（ADR-0012 §2）。</summary>
    Task AppendAsync(IReadOnlyList<ProcessActivity> processes, IReadOnlyList<NetworkActivity> connections, long lastRecordId, CancellationToken cancellationToken);

    /// <summary>上次写入的 Sysmon 记录号；从未写入过 → null。</summary>
    Task<long?> GetLastRecordIdAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ProcessActivity>> QueryProcessesAsync(ActivityFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<NetworkActivity>> QueryConnectionsAsync(ActivityFilter filter, CancellationToken cancellationToken);
}
