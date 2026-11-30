using Bulwark.Core.Activity;
using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Activity;
using Bulwark.Platform.Windows.Signing;
using Bulwark.Service.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Activity;

internal static class ActivityServiceCollectionExtensions
{
    /// <summary>
    /// 行为日志（T1.11）：Sysmon 检测与读取、activity.sysmon 运行体、按需查询。
    /// 存储（IActivityStore）与保留任务随存储层注册（AddBulwarkStorage；降级模式为 NullActivityStore）。
    /// </summary>
    public static IServiceCollection AddActivity(this IServiceCollection services)
    {
        services.TryAddSingleton<IFileSignatureInspector, FileSignatureInspector>();
        services.AddSingleton<ISysmonDetector>(sp => new SysmonDetector(
            sp.GetRequiredService<IFileSignatureInspector>(),
            SysmonDetector.GetRecommendedConfigPath(sp.GetRequiredService<IHostEnvironment>().IsDevelopment()),
            sp.GetRequiredService<ILogger<SysmonDetector>>()));
        services.AddSingleton<ISysmonEventReader, SysmonEventReader>();
        services.AddSingleton<ActivityQueryService>();
        services.AddFeature<SysmonIngestor>(ActivityFeatures.Sysmon);
        return services;
    }
}
