using Bulwark.Core.Features;

namespace Bulwark.Core.Safety;

/// <summary>已配置模式（缺省 Audit）经当前安全上限夹取后的有效模式；每次调用都现算，不缓存。</summary>
public sealed class FeatureModeProvider : IFeatureModeProvider
{
    /// <summary>代码中的默认模式一律是 Audit（ADR-0004 §1）。</summary>
    public const FeatureMode DefaultMode = FeatureMode.Audit;

    private readonly IFeatureModeConfiguration _configuration;
    private readonly ISafetyState _safetyState;

    public FeatureModeProvider(IFeatureModeConfiguration configuration, ISafetyState safetyState)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(safetyState);
        _configuration = configuration;
        _safetyState = safetyState;
    }

    public FeatureMode GetEffectiveMode(FeatureId feature) =>
        EffectiveMode.Clamp(_configuration.GetConfigured(feature), _safetyState.Current.Ceiling);
}
