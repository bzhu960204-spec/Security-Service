namespace Bulwark.Core.Safety;

public interface IFeatureModeProvider
{
    /// <summary>已经过安全上限夹取的有效模式；每次调用都按当前上限现算。</summary>
    FeatureMode GetEffectiveMode(FeatureId feature);
}
