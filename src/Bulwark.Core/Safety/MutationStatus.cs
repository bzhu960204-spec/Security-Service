namespace Bulwark.Core.Safety;

/// <summary>mutations 表中记录的状态（ADR-0005 §6）。</summary>
public enum MutationStatus
{
    Pending,
    Applied,
    Failed,

    /// <summary>启动时发现仍为 Pending：上次执行中途崩溃，无法确定是否已改动。</summary>
    Unknown,
    Reverted,
    RevertFailed,
}
