namespace Bulwark.Contracts;

public sealed record SafetyStatus
{
    public required SafetyCeiling Ceiling { get; init; }

    public required IReadOnlyList<SafetySource> Sources { get; init; }

    /// <summary>紧急开关的后台撤销是否仍在进行。</summary>
    public required bool PanicInProgress { get; init; }

    /// <summary>数据根不受信任导致的降级模式（ADR-0005 §2）。</summary>
    public required bool DegradedMode { get; init; }
}
