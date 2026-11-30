using Bulwark.Core.Safety;

namespace Bulwark.Core.Features;

/// <summary>功能的静态描述（ADR-0009 §1.1）。每个功能模块在依赖注入中注册一个实例。</summary>
public sealed record FeatureDescriptor(FeatureId Id, string DisplayName, string Description);
