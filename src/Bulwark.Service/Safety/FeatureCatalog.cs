using Bulwark.Core.Safety;

namespace Bulwark.Service.Safety;

/// <summary>服务中注册的功能。M0 没有任何功能模块；M1 起每个功能在此登记，启动时从 settings 读取其配置模式。</summary>
internal static class FeatureCatalog
{
    public static IReadOnlyList<FeatureId> All { get; } = [];
}
