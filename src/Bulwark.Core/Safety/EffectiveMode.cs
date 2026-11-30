namespace Bulwark.Core.Safety;

public static class EffectiveMode
{
    /// <summary>用安全上限“夹”功能模式（ADR-0004 §2 的表格）。</summary>
    public static FeatureMode Clamp(FeatureMode configured, SafetyCeiling ceiling) => ceiling switch
    {
        SafetyCeiling.Off => FeatureMode.Disabled,
        SafetyCeiling.ObserveOnly => configured == FeatureMode.Enforce ? FeatureMode.Audit : configured,
        SafetyCeiling.Full => configured,
        _ => FeatureMode.Disabled,
    };
}
