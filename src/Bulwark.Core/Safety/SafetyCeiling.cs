namespace Bulwark.Core.Safety;

/// <summary>安全上限（ADR-0004 §2）：决定功能模式最高能生效到哪一级。</summary>
public enum SafetyCeiling
{
    /// <summary>完全禁用：所有功能按 Disabled 处理。</summary>
    Off = 0,

    /// <summary>只记录：Enforce 降级为 Audit。</summary>
    ObserveOnly = 1,

    /// <summary>按功能模式执行。</summary>
    Full = 2,
}
