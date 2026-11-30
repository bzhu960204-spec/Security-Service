namespace Bulwark.Core.Safety;

/// <summary>已配置模式（缺省 Audit）经当前安全上限夹取后的有效模式；每次调用都现算，不缓存。</summary>
public sealed class FeatureModeProvider : IFeatureModeProvider
{
    /// <summary>代码中的默认模式一律是 Audit（ADR-0004 §1）。</summary>
    public const FeatureMode DefaultMode = FeatureMode.Audit;

    private readonly IReadOnlyDictionary<FeatureId, FeatureMode> _configured;
    private readonly ISafetyState _safetyState;

    public FeatureModeProvider(IReadOnlyDictionary<FeatureId, FeatureMode> configured, ISafetyState safetyState)
    {
        ArgumentNullException.ThrowIfNull(configured);
        ArgumentNullException.ThrowIfNull(safetyState);
        _configured = configured;
        _safetyState = safetyState;
    }

    public FeatureMode GetEffectiveMode(FeatureId feature)
    {
        var configured = _configured.TryGetValue(feature, out var mode) ? mode : DefaultMode;
        return EffectiveMode.Clamp(configured, _safetyState.Current.Ceiling);
    }
}
