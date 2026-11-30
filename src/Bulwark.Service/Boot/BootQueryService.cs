using Bulwark.Contracts;
using Bulwark.Core.Boot;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Boot;

/// <summary>
/// 开机耗时的按需只读查询（T1.12 §3、ADR-0009 §1.1）：不需要功能 ID，不存数据库。
/// 开机记录不会频繁变化，成功的结果按 Count 分别缓存 10 分钟；日志不可读时返回 Available == false，不缓存。
/// </summary>
internal sealed partial class BootQueryService(
    IBootPerformanceReader reader,
    TimeProvider timeProvider,
    ILogger<BootQueryService> logger)
{
    internal static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    private readonly Lock _sync = new();
    private readonly Dictionary<int, CacheEntry> _cache = [];

    public async Task<BootPerformanceInfo> GetAsync(int count, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_cache.TryGetValue(count, out var entry) && timeProvider.GetElapsedTime(entry.Timestamp) < CacheDuration)
            {
                return entry.Info;
            }
        }

        IReadOnlyList<BootRecord> boots;
        try
        {
            boots = await reader.ReadAsync(count, cancellationToken).ConfigureAwait(false);
        }
        catch (BootPerformanceUnavailableException ex)
        {
            LogUnavailable(ex.Message);
            return new BootPerformanceInfo { Available = false, UnavailableReason = ex.Message, Boots = [] };
        }

        var info = new BootPerformanceInfo { Available = true, Boots = [.. boots.Select(BootContractMapper.ToContract)] };
        lock (_sync)
        {
            _cache[count] = new CacheEntry(timeProvider.GetTimestamp(), info);
        }

        return info;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Boot performance is unavailable: {Reason}")]
    private partial void LogUnavailable(string reason);

    private sealed record CacheEntry(long Timestamp, BootPerformanceInfo Info);
}
