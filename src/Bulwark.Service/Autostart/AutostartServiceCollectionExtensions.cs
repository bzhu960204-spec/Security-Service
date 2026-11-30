using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Autostart;
using Bulwark.Platform.Windows.Signing;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Autostart;

internal static class AutostartServiceCollectionExtensions
{
    /// <summary>自启动采集（T1.7）：采集器、签名检查与按需查询。功能描述与运行体（autostart.guard）由 T1.8 注册。</summary>
    public static IServiceCollection AddAutostart(this IServiceCollection services)
    {
        services.AddSingleton<IFileSignatureInspector, FileSignatureInspector>();
        services.AddSingleton<IAutostartCollector, WindowsAutostartCollector>();
        services.AddSingleton<AutostartQueryService>();
        return services;
    }
}
