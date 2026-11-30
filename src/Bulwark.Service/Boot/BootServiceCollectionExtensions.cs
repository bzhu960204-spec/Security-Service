using Bulwark.Core.Boot;
using Bulwark.Platform.Windows.Boot;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Boot;

internal static class BootServiceCollectionExtensions
{
    /// <summary>开机耗时分析（T1.12）：按需只读查询，没有功能 ID 和后台运行体。</summary>
    public static IServiceCollection AddBoot(this IServiceCollection services)
    {
        services.AddSingleton<IBootPerformanceReader, WindowsBootPerformanceReader>();
        services.AddSingleton<BootQueryService>();
        return services;
    }
}
