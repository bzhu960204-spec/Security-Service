using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Checks;
using Bulwark.Platform.Windows.Compliance;
using Bulwark.Service.Features;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Compliance;

internal static class ComplianceServiceCollectionExtensions
{
    /// <summary>合规模块（T1.20）：事实采集、二十条规则、合规服务与 compliance.check 运行体。</summary>
    public static IServiceCollection AddCompliance(this IServiceCollection services)
    {
        services.AddSingleton<IComplianceFactSource, WindowsComplianceFactSource>();
        foreach (var check in ComplianceChecks.All)
        {
            services.AddSingleton(check);
        }

        services.AddSingleton<ComplianceService>();
        services.AddSingleton<IComplianceRunner>(sp => sp.GetRequiredService<ComplianceService>());
        // 作为 hosted service：启动时读回上次的报告，在 IPC 开始接受连接之前完成
        services.AddHostedService(sp => sp.GetRequiredService<ComplianceService>());
        services.AddFeature<ComplianceMonitor>(ComplianceFeatures.Check);
        return services;
    }
}
