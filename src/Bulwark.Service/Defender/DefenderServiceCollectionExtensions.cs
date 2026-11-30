using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Platform.Windows.Defender;
using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Service.Features;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Defender;

internal static class DefenderServiceCollectionExtensions
{
    /// <summary>Defender 模块（T1.2）：WMI 客户端、后台操作运行器、RPC 实现、defender.actions 与 defender.monitor。</summary>
    public static IServiceCollection AddDefender(this IServiceCollection services)
    {
        services.AddSingleton<IDefenderClient, WmiDefenderClient>();
        services.AddSingleton<ILocalDirectoryInspector, LocalDirectoryInspector>();
        services.AddSingleton(CreateRunner);
        services.AddSingleton<IDefenderOperationRunner>(sp => sp.GetRequiredService<DefenderOperationRunner>());
        services.AddSingleton<DefenderApi>();
        services.AddFeatureDescriptor(DefenderFeatures.Actions);
        services.AddFeature<DefenderMonitor>(DefenderFeatures.Monitor);
        return services;
    }

    // 后台任务使用服务停止令牌；操作开始 / 结束时推送 DefenderChanged（Core 不能引用 Contracts，由这里订阅）
    private static DefenderOperationRunner CreateRunner(IServiceProvider services)
    {
        var notifications = services.GetRequiredService<INotificationPublisher>();
        var runner = new DefenderOperationRunner(
            services.GetRequiredService<IDefenderClient>(),
            services.GetRequiredService<IEventPublisher>(),
            services.GetRequiredService<ICorrelationContext>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<DefenderOperationRunner>>(),
            services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
        runner.StateChanged += (_, _) => notifications.Publish(new ServerNotification { Topic = NotificationTopic.DefenderChanged });
        return runner;
    }
}
