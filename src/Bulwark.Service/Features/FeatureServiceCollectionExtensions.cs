using Bulwark.Core.Features;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Features;

/// <summary>功能模块的注册入口（ADR-0009 §1、M1 全局约定）。</summary>
public static class FeatureServiceCollectionExtensions
{
    /// <summary>登记一个没有后台运行体的功能（只有模式）。</summary>
    public static IServiceCollection AddFeatureDescriptor(this IServiceCollection services, FeatureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(descriptor);

        services.AddSingleton(descriptor);
        return services;
    }

    /// <summary>登记一个有后台运行体的功能。运行体的 Id 必须与描述一致，否则启动失败。</summary>
    public static IServiceCollection AddFeature<TFeature>(this IServiceCollection services, FeatureDescriptor descriptor)
        where TFeature : class, IFeature
    {
        services.AddFeatureDescriptor(descriptor);
        services.AddSingleton<IFeature, TFeature>();
        return services;
    }

    /// <summary>功能宿主本身（ServiceHost 调用一次）。</summary>
    internal static IServiceCollection AddFeatureHost(this IServiceCollection services)
    {
        services.AddSingleton<FeatureRegistry>();
        services.AddSingleton<FeatureModeConfiguration>();
        services.AddSingleton<IFeatureModeConfiguration>(sp => sp.GetRequiredService<FeatureModeConfiguration>());
        services.AddSingleton<FeatureSupervisor>();
        services.AddHostedService(sp => sp.GetRequiredService<FeatureSupervisor>());
        return services;
    }
}
