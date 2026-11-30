using System.Text.Json;

using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;

using Microsoft.Extensions.Logging;

namespace Bulwark.Core.Safety;

/// <summary>
/// 紧急开关（ADR-0004 §4）。同步阶段（写标记、上限降为 Off）在返回任务之前完成；
/// 后台撤销阶段只使用服务的停止令牌，调用方放弃等待不会中断撤销。
/// </summary>
public sealed partial class PanicCoordinator
{
    private const string DefaultReason = "紧急开关";

    private readonly IPanicFlagStore _panicFlag;
    private readonly ISafetyState _safetyState;
    private readonly IMutationStore _store;
    private readonly IMutationGate _gate;
    private readonly IReadOnlyList<IPanicHandler> _handlers;
    private readonly IEventStore _events;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PanicCoordinator> _logger;
    private readonly CancellationToken _stoppingToken;
    private readonly Lock _sync = new();
    private Task<PanicOutcome>? _current;

    /// <param name="stoppingToken">服务生命周期的停止令牌（例如 IHostApplicationLifetime.ApplicationStopping）。</param>
    public PanicCoordinator(
        IPanicFlagStore panicFlag,
        ISafetyState safetyState,
        IMutationStore store,
        IMutationGate gate,
        IEnumerable<IPanicHandler> handlers,
        IEventStore events,
        TimeProvider timeProvider,
        ILogger<PanicCoordinator> logger,
        CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(panicFlag);
        ArgumentNullException.ThrowIfNull(safetyState);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _panicFlag = panicFlag;
        _safetyState = safetyState;
        _store = store;
        _gate = gate;
        _handlers = [.. handlers];
        _events = events;
        _timeProvider = timeProvider;
        _logger = logger;
        _stoppingToken = stoppingToken;
    }

    public bool IsInProgress
    {
        get
        {
            lock (_sync)
            {
                return _current is { IsCompleted: false };
            }
        }
    }

    /// <summary>同步阶段完成后返回代表后台撤销阶段的任务。撤销进行中再次调用 → 返回同一个任务。</summary>
    public Task<PanicOutcome> TriggerAsync(string? reason, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var detail = string.IsNullOrWhiteSpace(reason) ? DefaultReason : reason;

        lock (_sync)
        {
            if (_current is { IsCompleted: false } running)
            {
                return running;
            }

            // 同步阶段：完成后系统已处于完全禁用状态
            try
            {
                _panicFlag.Write(reason, _timeProvider.GetUtcNow());
            }
            catch (Exception ex)
            {
                // 运行时上限仍会降为 Off；只是服务重启后不再保持
                LogPanicFlagWriteFailed(ex);
            }

            try
            {
                _safetyState.Lower(SafetyCeiling.Off, SafetySourceNames.RuntimePanic, detail);
            }
            catch (AggregateException ex)
            {
                // 上限在通知订阅者之前已经生效；某个订阅者失败不能阻止撤销阶段
                LogChangedSubscriberFailed(ex);
            }

            LogPanicTriggered(detail, context.ActorSid);

            var panicContext = context with { Trigger = "panic" };
            _current = Task.Run(() => RevertAllAsync(detail, panicContext), CancellationToken.None);
            return _current;
        }
    }

    // 后台阶段：任何异常都在这里捕获并记录，不会成为未观察的任务异常
    private async Task<PanicOutcome> RevertAllAsync(string reason, MutationContext context)
    {
        var items = new List<PanicItemOutcome>();
        var reverted = 0;
        var failed = 0;
        try
        {
            // 先等闸门中正在执行的改动结束：否则它的记录此刻仍是 Pending，不在可撤销列表中，执行完后就成了漏网之鱼。
            // 上限已经是 Off，之后进入闸门的改动一律跳过
            await _gate.WaitForIdleAsync(_stoppingToken).ConfigureAwait(false);
            var records = await _store.GetRevertibleAsync(_stoppingToken).ConfigureAwait(false);
            foreach (var record in records)
            {
                try
                {
                    var outcome = await _gate.RevertAsync(record.Id, context, _stoppingToken).ConfigureAwait(false);
                    if (outcome.Disposition == MutationDisposition.Applied)
                    {
                        reverted++;
                        items.Add(new PanicItemOutcome($"撤销：{record.Description}", true, null));
                    }
                    else
                    {
                        failed++;
                        items.Add(new PanicItemOutcome($"撤销：{record.Description}", false, outcome.Error));
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    LogItemFailed(ex, record.Id);
                    items.Add(new PanicItemOutcome($"撤销：{record.Description}", false, "撤销时发生错误"));
                }
            }

            foreach (var handler in _handlers)
            {
                try
                {
                    await handler.ExecuteAsync(_stoppingToken).ConfigureAwait(false);
                    items.Add(new PanicItemOutcome($"恢复：{handler.Name}", true, null));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    LogHandlerFailed(ex, handler.Name);
                    items.Add(new PanicItemOutcome($"恢复：{handler.Name}", false, "执行时发生错误"));
                }
            }
        }
        catch (OperationCanceledException ex)
        {
            // 服务正在停止：未完成的项在下次紧急开关时继续（记录状态仍为 Applied / Unknown）
            failed++;
            LogInterrupted(ex);
            items.Add(new PanicItemOutcome("服务停止，撤销未完成", false, null));
        }
        catch (Exception ex)
        {
            failed++;
            LogInterrupted(ex);
            items.Add(new PanicItemOutcome("读取改动记录失败", false, null));
        }

        var result = new PanicOutcome(reverted, failed, items);
        await WriteAuditAsync(reason, context, result).ConfigureAwait(false);
        LogPanicCompleted(reverted, failed);
        return result;
    }

    private async Task WriteAuditAsync(string reason, MutationContext context, PanicOutcome result)
    {
        try
        {
            await _events.AppendAsync(
            [
                new SecurityEvent
                {
                    OccurredAt = _timeProvider.GetUtcNow(),
                    Category = EventCategories.Audit,
                    Kind = EventKinds.AdminPanic,
                    Severity = EventSeverity.Critical,
                    Outcome = result.FailedCount == 0 ? EventOutcome.Reverted : EventOutcome.Failed,
                    Summary = $"紧急开关：已进入完全禁用状态，撤销 {result.RevertedCount} 项，失败 {result.FailedCount} 项",
                    DataJson = JsonSerializer.Serialize(new PanicAuditData(reason, result.RevertedCount, result.FailedCount, result.Items)),
                    CorrelationId = context.CorrelationId,
                    ActorSid = context.ActorSid,
                },
            ], CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogAuditFailed(ex);
        }
    }

    [LoggerMessage(EventId = LogEventIds.SafetyCeilingLowered, Level = LogLevel.Warning,
        Message = "Panic triggered: safety ceiling lowered to Off ({Reason}), actor {ActorSid}")]
    private partial void LogPanicTriggered(string reason, string? actorSid);

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing the panic flag failed; the ceiling is Off for this run only")]
    private partial void LogPanicFlagWriteFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A safety ceiling subscriber failed while handling the panic; the ceiling is Off")]
    private partial void LogChangedSubscriberFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Panic revert of mutation {MutationId} failed")]
    private partial void LogItemFailed(Exception exception, long mutationId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Panic handler {Handler} failed")]
    private partial void LogHandlerFailed(Exception exception, string handler);

    [LoggerMessage(Level = LogLevel.Error, Message = "Panic revert phase interrupted")]
    private partial void LogInterrupted(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing the panic audit event failed")]
    private partial void LogAuditFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Panic revert phase completed: {Reverted} reverted, {Failed} failed")]
    private partial void LogPanicCompleted(int reverted, int failed);

    private sealed record PanicAuditData(string Reason, int Reverted, int Failed, IReadOnlyList<PanicItemOutcome> Items);
}
