using Bulwark.Core.Events;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Events;

/// <summary>
/// 缓冲发布器的泵（ADR-0009 §2.1）：每批最多 500 条或等待最多 1 秒，批量写入；写入失败记录 Error 后丢弃本批（不重试）。
/// 被丢弃的事件数最多每分钟记录一次 Warning。服务停止时把队列中剩余的事件写完（最多等 5 秒）。
/// </summary>
internal sealed partial class EventPublisherPump(
    BufferedEventPublisher publisher,
    IEventStore store,
    TimeProvider timeProvider,
    ILogger<EventPublisherPump> logger) : BackgroundService
{
    internal const int MaxBatchSize = 500;
    internal static readonly TimeSpan BatchWindow = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan DropReportInterval = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(5);

    private long _lastDropReport;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _lastDropReport = timeProvider.GetTimestamp();
        var reader = publisher.Reader;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (await WaitForDataAsync(DropReportInterval, stoppingToken).ConfigureAwait(false))
                {
                    var batch = await ReadBatchAsync().ConfigureAwait(false);
                    // 已经从队列取出的事件不因服务停止而丢弃：写入本身很快，不使用停止令牌
                    await WriteAsync(batch, CancellationToken.None).ConfigureAwait(false);
                }

                ReportDropped(force: false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 服务停止
        }

        await DrainAsync().ConfigureAwait(false);
        ReportDropped(force: true);

        bool TryReadInto(List<SecurityEvent> batch)
        {
            while (batch.Count < MaxBatchSize && reader.TryRead(out var item))
            {
                batch.Add(item);
            }

            return batch.Count >= MaxBatchSize;
        }

        // 窗口最长 1 秒，不响应停止令牌：已取出的事件留在本批中一起写入
        async Task<List<SecurityEvent>> ReadBatchAsync()
        {
            var batch = new List<SecurityEvent>(MaxBatchSize);
            var started = timeProvider.GetTimestamp();
            while (!TryReadInto(batch))
            {
                var remaining = BatchWindow - timeProvider.GetElapsedTime(started);
                if (remaining <= TimeSpan.Zero || !await WaitForDataAsync(remaining, CancellationToken.None).ConfigureAwait(false))
                {
                    break;
                }
            }

            return batch;
        }
    }

    /// <summary>等待队列中有数据，最多等 timeout；超时返回 false。服务停止时抛出取消异常。</summary>
    private async Task<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken stoppingToken)
    {
        using var timeoutCts = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeoutCts.Token);
        try
        {
            return await publisher.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task WriteAsync(List<SecurityEvent> batch, CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            await store.AppendAsync(batch, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 不重试，避免内存堆积（ADR-0009 §2.1）
            LogWriteFailed(ex, batch.Count);
        }
    }

    private async Task DrainAsync()
    {
        using var timeout = new CancellationTokenSource(DrainTimeout, timeProvider);
        try
        {
            var batch = new List<SecurityEvent>(MaxBatchSize);
            while (publisher.Reader.TryRead(out var item))
            {
                batch.Add(item);
                if (batch.Count >= MaxBatchSize)
                {
                    await WriteAsync(batch, timeout.Token).ConfigureAwait(false);
                    batch = new List<SecurityEvent>(MaxBatchSize);
                }
            }

            await WriteAsync(batch, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            LogDrainTimedOut(DrainTimeout.TotalSeconds);
        }
    }

    private void ReportDropped(bool force)
    {
        if (!force && timeProvider.GetElapsedTime(_lastDropReport) < DropReportInterval)
        {
            return;
        }

        _lastDropReport = timeProvider.GetTimestamp();
        var dropped = publisher.TakeDroppedCount();
        if (dropped > 0)
        {
            LogDropped(dropped);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing a batch of {Count} published event(s) failed; the batch was discarded")]
    private partial void LogWriteFailed(Exception exception, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} published event(s) were dropped because the queue was full")]
    private partial void LogDropped(long count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing queued events did not finish within {Seconds} seconds during shutdown")]
    private partial void LogDrainTimedOut(double seconds);
}
