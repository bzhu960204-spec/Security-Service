using Bulwark.Core.Retention;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Events;

/// <summary>数据保留（ADR-0009 §2.3）：启动后 10 分钟首次运行，之后每 24 小时；单个任务失败不影响其他任务。</summary>
internal sealed partial class RetentionService(
    IEnumerable<IRetentionTask> tasks,
    TimeProvider timeProvider,
    ILogger<RetentionService> logger) : BackgroundService
{
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IReadOnlyList<IRetentionTask> _tasks = [.. tasks];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, timeProvider, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(Interval, timeProvider, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 服务停止
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        foreach (var task in _tasks)
        {
            try
            {
                var deleted = await task.PruneAsync(timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                LogPruned(task.Name, deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogTaskFailed(ex, task.Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention task {Task} deleted {Count} row(s)")]
    private partial void LogPruned(string task, long count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Retention task {Task} failed")]
    private partial void LogTaskFailed(Exception exception, string task);
}
