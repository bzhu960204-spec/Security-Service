namespace Bulwark.Core.Activity;

/// <summary>读取 Sysmon 事件日志（ADR-0012 §2）。日志不存在或无权读取 → <see cref="SysmonLogUnavailableException"/>。</summary>
public interface ISysmonEventReader
{
    /// <summary>
    /// 读取 EventRecordID &gt; afterRecordId 的事件 1 和 3，最多 maxEvents 条。afterRecordId 为 null 时返回最新记录号、
    /// 不返回事件（首次运行不回补）。
    /// </summary>
    Task<SysmonEventBatch> ReadAsync(long? afterRecordId, int maxEvents, CancellationToken cancellationToken);
}
