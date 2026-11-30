using Bulwark.Core.Safety;

namespace Bulwark.Core.Features;

/// <summary>功能的后台运行体（ADR-0009 §1.2）。</summary>
public interface IFeature
{
    FeatureId Id { get; }

    /// <summary>
    /// 运行直到 cancellationToken 被取消。宿主只在有效模式不是 Disabled 时调用；
    /// 有效模式变为 Disabled 时取消令牌。未被取消就返回（包括正常返回）视为故障。
    /// 运行体在每次做决定时自行读取 IFeatureModeProvider（Audit / Enforce 的切换不重启运行体）。
    /// </summary>
    Task RunAsync(CancellationToken cancellationToken);
}
