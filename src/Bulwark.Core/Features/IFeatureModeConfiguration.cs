using Bulwark.Core.Safety;

namespace Bulwark.Core.Features;

/// <summary>可修改的功能模式（ADR-0009 §1.3）。</summary>
public interface IFeatureModeConfiguration
{
    /// <summary>未配置 → Audit（ADR-0004 §1）。</summary>
    FeatureMode GetConfigured(FeatureId feature);

    /// <summary>写入 settings（feature.&lt;id&gt;.mode）后再更新内存；actorSid 为管理员 SID。未登记的功能 → ArgumentException。</summary>
    Task SetConfiguredAsync(FeatureId feature, FeatureMode mode, string actorSid, CancellationToken cancellationToken);

    event EventHandler<FeatureId>? Changed;
}
