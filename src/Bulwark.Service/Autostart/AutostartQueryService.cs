using Bulwark.Core.Autostart;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Autostart;

/// <summary>
/// 按需读取自启动项（T1.7 §4）：只读，不受功能模式限制（ADR-0009 §1.1）。结果缓存 30 秒；
/// 采集进行中的并发请求共享同一次采集。调用方取消只是不再等待。
/// </summary>
internal sealed partial class AutostartQueryService : IDisposable
{
    internal static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private readonly IAutostartCollector _collector;
    private readonly TimeProvider _time;
    private readonly ILogger<AutostartQueryService> _logger;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _sync = new();
    private Task<AutostartSnapshot>? _running;
    private AutostartSnapshot? _cached;
    private long _cachedAt;

    public AutostartQueryService(IAutostartCollector collector, TimeProvider timeProvider, ILogger<AutostartQueryService> logger)
    {
        _collector = collector;
        _time = timeProvider;
        _logger = logger;
    }

    public Task<AutostartSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        Task<AutostartSnapshot> run;
        lock (_sync)
        {
            if (_cached is { } cached && _time.GetElapsedTime(_cachedAt) < CacheDuration)
            {
                return Task.FromResult(cached);
            }

            // Task.Run：采集不在锁内同步执行
            run = _running ??= Task.Run(CollectAsync, CancellationToken.None);
        }

        return run.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    private async Task<AutostartSnapshot> CollectAsync()
    {
        try
        {
            var started = _time.GetTimestamp();
            var snapshot = await _collector.CollectAsync(_stopping.Token).ConfigureAwait(false);
            lock (_sync)
            {
                _cached = snapshot;
                _cachedAt = _time.GetTimestamp();
            }

            var elapsedMs = (long)_time.GetElapsedTime(started).TotalMilliseconds;
            LogCollected(snapshot.Entries.Count, snapshot.Errors.Count, elapsedMs);
            return snapshot;
        }
        finally
        {
            lock (_sync)
            {
                _running = null;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Collected {Entries} autostart entries ({Errors} unreadable locations) in {ElapsedMs} ms")]
    private partial void LogCollected(int entries, int errors, long elapsedMs);
}
