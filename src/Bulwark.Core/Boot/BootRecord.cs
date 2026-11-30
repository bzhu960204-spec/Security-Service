namespace Bulwark.Core.Boot;

/// <summary>一次开机（Diagnostics-Performance 事件 100 及其后的降速事件）。</summary>
/// <param name="BootTimeMs">事件 100 的 BootTime。</param>
/// <param name="PostBootTimeMs">事件 100 的 BootPostBootTime。</param>
/// <param name="Degradations">按 DegradationTimeMs 倒序。</param>
public sealed record BootRecord(
    DateTimeOffset BootStartedAt,
    long BootTimeMs,
    long MainPathBootTimeMs,
    long PostBootTimeMs,
    IReadOnlyList<BootDegradation> Degradations);
