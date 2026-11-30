using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Facts;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>
/// 合规事实采集（ADR-0010 §1–§2）：八组事实并行读取，每组限时 15 秒；一组失败或超时只让这组变为不可用。
/// 除取消外不抛出异常。全部只读。
/// </summary>
public sealed partial class WindowsComplianceFactSource : IComplianceFactSource
{
    internal const string TimeoutReason = "读取超时";

    internal static readonly TimeSpan CollectorTimeout = TimeSpan.FromSeconds(15);

    private readonly ComplianceFactCollectors _collectors;
    private readonly TimeProvider _time;
    private readonly ILogger<WindowsComplianceFactSource> _logger;

    public WindowsComplianceFactSource(TimeProvider timeProvider, ILogger<WindowsComplianceFactSource> logger)
        : this(ComplianceFactCollectors.CreateDefault(), timeProvider, logger)
    {
    }

    internal WindowsComplianceFactSource(
        ComplianceFactCollectors collectors,
        TimeProvider timeProvider,
        ILogger<WindowsComplianceFactSource> logger)
    {
        ArgumentNullException.ThrowIfNull(collectors);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _collectors = collectors;
        _time = timeProvider;
        _logger = logger;
    }

    public async Task<ComplianceFacts> CollectAsync(CancellationToken cancellationToken)
    {
        var collectedAt = _time.GetUtcNow();
        var os = RunAsync(_collectors.Os, "os", cancellationToken);
        var defender = RunAsync(_collectors.Defender, "defender", cancellationToken);
        var firewall = RunAsync(_collectors.Firewall, "firewall", cancellationToken);
        var encryption = RunAsync(_collectors.Encryption, "encryption", cancellationToken);
        var updates = RunAsync(_collectors.Updates, "updates", cancellationToken);
        var accounts = RunAsync(_collectors.Accounts, "accounts", cancellationToken);
        var secureBoot = RunAsync(_collectors.SecureBoot, "secure-boot", cancellationToken);
        var hardening = RunAsync(_collectors.Hardening, "hardening", cancellationToken);
        await Task.WhenAll(os, defender, firewall, encryption, updates, accounts, secureBoot, hardening).ConfigureAwait(false);

        return new ComplianceFacts
        {
            CollectedAt = collectedAt,
            Os = await os.ConfigureAwait(false),
            Defender = await defender.ConfigureAwait(false),
            Firewall = await firewall.ConfigureAwait(false),
            Encryption = await encryption.ConfigureAwait(false),
            Updates = await updates.ConfigureAwait(false),
            Accounts = await accounts.ConfigureAwait(false),
            SecureBoot = await secureBoot.ConfigureAwait(false),
            Hardening = await hardening.ConfigureAwait(false),
        };
    }

    private async Task<Fact<T>> RunAsync<T>(IFactCollector<T> collector, string group, CancellationToken cancellationToken)
        where T : class
    {
        using var timeout = new CancellationTokenSource(CollectorTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            // WMI 调用是同步阻塞的、不一定响应取消：放到线程池并在超时后放弃等待
            return await Task.Run(() => collector.CollectAsync(linked.Token), linked.Token)
                .WaitAsync(linked.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(group, CollectorTimeout.TotalSeconds);
            return Fact<T>.Unavailable(TimeoutReason);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 每组独立：一组失败只让这组不可用（ADR-0010 §1）
            LogCollectorFailed(ex, group);
            return Fact<T>.Unavailable(collector.FailureReason);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Collecting compliance facts for {Group} failed")]
    private partial void LogCollectorFailed(Exception exception, string group);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Collecting compliance facts for {Group} timed out after {Seconds} seconds")]
    private partial void LogTimedOut(string group, double seconds);
}
