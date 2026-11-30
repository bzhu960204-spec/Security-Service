using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Features;

/// <summary>内存中的功能模式配置；<see cref="Set"/> 立即生效并触发 Changed。</summary>
internal sealed class InMemoryFeatureModeConfiguration : IFeatureModeConfiguration
{
    private readonly Lock _sync = new();
    private readonly Dictionary<FeatureId, FeatureMode> _modes = [];

    public InMemoryFeatureModeConfiguration(params (FeatureId Feature, FeatureMode Mode)[] modes)
    {
        foreach (var (feature, mode) in modes)
        {
            _modes[feature] = mode;
        }
    }

    public event EventHandler<FeatureId>? Changed;

    public FeatureMode GetConfigured(FeatureId feature)
    {
        lock (_sync)
        {
            return _modes.TryGetValue(feature, out var mode) ? mode : FeatureModeProvider.DefaultMode;
        }
    }

    public void Set(FeatureId feature, FeatureMode mode)
    {
        lock (_sync)
        {
            _modes[feature] = mode;
        }

        Changed?.Invoke(this, feature);
    }

    public Task SetConfiguredAsync(FeatureId feature, FeatureMode mode, string actorSid, CancellationToken cancellationToken)
    {
        Set(feature, mode);
        return Task.CompletedTask;
    }
}
