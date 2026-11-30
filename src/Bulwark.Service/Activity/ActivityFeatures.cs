using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Service.Activity;

/// <summary>行为日志登记的功能（ADR-0009 §1.1）。</summary>
internal static class ActivityFeatures
{
    public static FeatureDescriptor Sysmon { get; } = new(
        new FeatureId("activity.sysmon"),
        "行为日志",
        "读取微软 Sysmon 记录的进程启动和网络连接，保存在本机数据库中。只读取，不改动系统。");
}
