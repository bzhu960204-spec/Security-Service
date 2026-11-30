using Bulwark.Core.Defender;
using Bulwark.Core.Features;

namespace Bulwark.Service.Defender;

/// <summary>Defender 模块登记的功能（ADR-0009 §1.1）。</summary>
internal static class DefenderFeatures
{
    public static FeatureDescriptor Actions { get; } = new(
        DefenderFeatureIds.Actions,
        "病毒查杀操作",
        "发起 Defender 扫描、更新病毒库。只记录模式下照常执行；完全禁用时不执行。");

    public static FeatureDescriptor Monitor { get; } = new(
        DefenderFeatureIds.Monitor,
        "Defender 监控",
        "每分钟读取一次 Defender 防护状态和威胁记录，发现新威胁或防护被关闭时记录事件。只读取，不改动系统。");
}
