namespace Bulwark.Core.Activity;

/// <summary>
/// 一次读取的结果。LastRecordId 是下次续读的起点；GapDetected 表示 GapFrom–GapTo 的记录在读取之前已被覆盖（ADR-0012 §2）。
/// </summary>
public sealed record SysmonEventBatch(
    IReadOnlyList<ProcessActivity> Processes,
    IReadOnlyList<NetworkActivity> Connections,
    long LastRecordId,
    bool GapDetected,
    long? GapFrom,
    long? GapTo);
