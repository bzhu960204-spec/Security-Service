using Bulwark.Core.Features;
using Bulwark.Core.Safety;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Compliance;

/// <summary>compliance.check 的后台运行体：启动 2 分钟后运行一次，之后每 6 小时一次。单次失败只记录，不退出。</summary>
internal sealed partial class ComplianceMonitor(
    IComplianceRunner runner,
    TimeProvider timeProvider,
    ILogger<ComplianceMonitor> logger) : IFeature
{
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    public FeatureId Id => ComplianceFeatures.Check.Id;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(InitialDelay, timeProvider, cancellationToken).ConfigureAwait(false);
        while (true)
        {
            try
            {
                await runner.RunAsync("auto", cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 不让运行体退出：退出会被功能宿主当作故障并退避
                LogRunFailed(ex);
            }

            await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled compliance check failed; retrying at the next interval")]
    private partial void LogRunFailed(Exception exception);
}
