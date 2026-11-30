using Bulwark.Core.Safety;

namespace Bulwark.Core.Defender;

/// <summary>Defender 模块的功能 ID（ADR-0009 §1.1）。显示名与描述在 Service 中登记。</summary>
public static class DefenderFeatureIds
{
    /// <summary>病毒查杀操作：扫描、更新病毒库（Operate，ADR-0009 §6）。</summary>
    public static readonly FeatureId Actions = new("defender.actions");

    /// <summary>Defender 监控：每 60 秒读取防护状态与新威胁（只读）。</summary>
    public static readonly FeatureId Monitor = new("defender.monitor");
}
