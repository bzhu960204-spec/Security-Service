using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Service.Compliance;

/// <summary>合规模块登记的功能（ADR-0009 §1.1）。compliance.remediate 由 T1.6 登记。</summary>
internal static class ComplianceFeatures
{
    public static FeatureDescriptor Check { get; } = new(
        new FeatureId("compliance.check"),
        "合规检查",
        "定时检查系统的安全设置是否达标。只读取设置，不改动系统。");
}
