namespace Bulwark.Core.Autostart;

/// <summary>一次完整采集的结果。Errors 中列出的位置这次没有数据（ADR-0011 §2.3）。</summary>
public sealed record AutostartSnapshot(
    DateTimeOffset CollectedAt,
    IReadOnlyList<AutostartEntry> Entries,
    IReadOnlyList<AutostartSourceError> Errors);
