using System.Text.Json;

using Bulwark.Core.Events;

using Microsoft.Extensions.Logging;

namespace Bulwark.Core.Safety;

/// <summary>
/// 改动闸门（ADR-0004 §3）。内部串行；每次调用都重新读取有效模式；
/// 除取消外不抛出异常。<c>ApplyAsync</c> 只允许在本文件中调用（由架构测试保证）。
/// </summary>
public sealed partial class MutationGate : IMutationGate, IDisposable
{
    private const int MaxErrorLength = 500;

    // 面向调用方的错误字段只能是固定中文短句，不含异常消息（ADR-0009 §5.3、T0.11 O3）
    private const string ApplyFailedError = "执行失败";
    private const string RevertFailedError = "撤销失败";

    private readonly IFeatureModeProvider _modes;
    private readonly IMutationStore _store;
    private readonly IEventStore _events;
    private readonly Dictionary<string, IUndoHandler> _undoHandlers;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MutationGate> _logger;
    private readonly SemaphoreSlim _serial = new(1, 1);

    public MutationGate(
        IFeatureModeProvider modes,
        IMutationStore store,
        IEventStore events,
        IEnumerable<IUndoHandler> undoHandlers,
        TimeProvider timeProvider,
        ILogger<MutationGate> logger)
    {
        ArgumentNullException.ThrowIfNull(modes);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(undoHandlers);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _modes = modes;
        _store = store;
        _events = events;
        // 同一 UndoType 注册两次会让撤销行为不确定：启动时就失败
        _undoHandlers = undoHandlers.ToDictionary(h => h.UndoType, StringComparer.Ordinal);
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<MutationOutcome> ExecuteAsync(ISystemMutation mutation, MutationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        ArgumentNullException.ThrowIfNull(context);

        await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var mode = _modes.GetEffectiveMode(mutation.Feature);
            if (!ShouldApply(mode, mutation.Kind))
            {
                return await NotAppliedAsync(mutation, mode, context).ConfigureAwait(false);
            }

            return await ApplyCoreAsync(mutation, mode, context, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _serial.Release();
        }
    }

    public async Task<MutationOutcome> RevertAsync(long mutationRecordId, MutationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            MutationRecord? record;
            try
            {
                record = await _store.GetAsync(mutationRecordId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogStoreFailed(ex, mutationRecordId);
                return new MutationOutcome(MutationDisposition.Failed, FeatureMode.Disabled, mutationRecordId, "无法读取改动记录");
            }

            if (record is null)
            {
                return new MutationOutcome(MutationDisposition.Failed, FeatureMode.Disabled, mutationRecordId, "找不到改动记录");
            }

            // 撤销不经过有效模式判断（ADR-0004 §4）；有效模式只用于记录
            var mode = _modes.GetEffectiveMode(record.Feature);
            if (record.Status is not (MutationStatus.Applied or MutationStatus.Unknown))
            {
                return new MutationOutcome(MutationDisposition.Failed, mode, record.Id, "该改动不可撤销");
            }

            string? error = null;
            string? storedError = null;
            if (record.Undo is null)
            {
                error = "该改动没有撤销信息";
            }
            else if (!_undoHandlers.TryGetValue(record.Undo.UndoType, out var handler))
            {
                error = "没有对应的撤销程序";
                storedError = $"No undo handler registered for '{record.Undo.UndoType}'";
            }
            else
            {
                try
                {
                    await handler.RevertAsync(record.Undo, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    LogRevertFailed(ex, record.Id);
                    // 原始异常消息只写入 mutations.error 和诊断日志；面向调用方的是固定短句（ADR-0009 §5.3）
                    error = RevertFailedError;
                    storedError = Truncate(ex.Message);
                }
            }

            if (error is not null)
            {
                var toStore = storedError ?? error;
                await TryStoreAsync(() => _store.MarkRevertFailedAsync(record.Id, toStore, CancellationToken.None), record.Id).ConfigureAwait(false);
                await AppendEventAsync(record, mode, context, EventKinds.MutationRevertFailed, EventOutcome.Failed,
                    EventSeverity.Warning, $"撤销失败：{record.Description}", error).ConfigureAwait(false);
                return new MutationOutcome(MutationDisposition.Failed, mode, record.Id, error);
            }

            await TryStoreAsync(() => _store.MarkRevertedAsync(record.Id, _timeProvider.GetUtcNow(), CancellationToken.None), record.Id).ConfigureAwait(false);
            await AppendEventAsync(record, mode, context, EventKinds.MutationReverted, EventOutcome.Reverted,
                EventSeverity.Info, $"已撤销：{record.Description}", null).ConfigureAwait(false);
            return new MutationOutcome(MutationDisposition.Applied, mode, record.Id, null);
        }
        finally
        {
            _serial.Release();
        }
    }

    public async Task WaitForIdleAsync(CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
        _serial.Release();
    }

    public void Dispose() => _serial.Dispose();

    // Operate 类只要不是 Disabled 就执行；其他类只有 Enforce 才执行
    private static bool ShouldApply(FeatureMode mode, MutationKind kind) =>
        mode == FeatureMode.Enforce || (mode != FeatureMode.Disabled && kind == MutationKind.Operate);

    private async Task<MutationOutcome> NotAppliedAsync(ISystemMutation mutation, FeatureMode mode, MutationContext context)
    {
        if (mode == FeatureMode.Disabled)
        {
            LogSkipped(mutation.Feature.Value, mutation.Subject);
            return new MutationOutcome(MutationDisposition.Skipped, mode, null, null);
        }

        await AppendEventAsync(mutation, mode, context, EventKinds.MutationSimulated, EventOutcome.Simulated,
            EventSeverity.Info, $"已记录（只记录模式）：本应{mutation.Description}", null).ConfigureAwait(false);
        return new MutationOutcome(MutationDisposition.Simulated, mode, null, null);
    }

    private async Task<MutationOutcome> ApplyCoreAsync(
        ISystemMutation mutation,
        FeatureMode mode,
        MutationContext context,
        CancellationToken cancellationToken)
    {
        // 无法备份就不改
        UndoRecord? undo;
        try
        {
            undo = await mutation.CaptureUndoAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogCaptureFailed(ex, mutation.Feature.Value, mutation.Subject);
            return await FailWithoutRecordAsync(mutation, mode, context, "无法备份撤销信息，未执行").ConfigureAwait(false);
        }

        // 备份可能耗时，其间紧急开关可能已经降低上限：写入记录、执行之前再读一次
        mode = _modes.GetEffectiveMode(mutation.Feature);
        if (!ShouldApply(mode, mutation.Kind))
        {
            return await NotAppliedAsync(mutation, mode, context).ConfigureAwait(false);
        }

        if (undo is null && mutation.Kind == MutationKind.Remediate)
        {
            return await FailWithoutRecordAsync(mutation, mode, context, "修复类操作必须可撤销，未执行").ConfigureAwait(false);
        }

        long id;
        try
        {
            id = await _store.InsertPendingAsync(new MutationRecord
            {
                Feature = mutation.Feature,
                Kind = mutation.Kind,
                Subject = mutation.Subject,
                Description = mutation.Description,
                Undo = undo,
                Status = MutationStatus.Pending,
                Trigger = context.Trigger,
                CorrelationId = context.CorrelationId,
                ActorSid = context.ActorSid,
                CreatedAt = _timeProvider.GetUtcNow(),
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 没有记录就无法撤销：不执行
            LogStoreFailed(ex, null);
            return await FailWithoutRecordAsync(mutation, mode, context, "无法写入改动记录，未执行").ConfigureAwait(false);
        }

        try
        {
            await mutation.ApplyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 可能已部分执行：立即标为 Unknown，使本次运行中的紧急开关也能撤销它（T0.11 O2）
            await TryStoreAsync(() => _store.MarkUnknownAsync(id, CancellationToken.None), id).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            LogApplyFailed(ex, id, mutation.Feature.Value);
            // 原始异常消息只写入 mutations.error 和诊断日志；面向调用方的是固定短句（ADR-0009 §5.3）
            var storedError = Truncate(ex.Message);
            await TryStoreAsync(() => _store.MarkFailedAsync(id, storedError, CancellationToken.None), id).ConfigureAwait(false);
            await AppendEventAsync(mutation, mode, context, EventKinds.MutationFailed, EventOutcome.Failed,
                EventSeverity.Warning, $"执行失败：{mutation.Description}", ApplyFailedError, id).ConfigureAwait(false);
            return new MutationOutcome(MutationDisposition.Failed, mode, id, ApplyFailedError);
        }

        await TryStoreAsync(() => _store.MarkAppliedAsync(id, _timeProvider.GetUtcNow(), CancellationToken.None), id).ConfigureAwait(false);
        await AppendEventAsync(mutation, mode, context, EventKinds.MutationApplied,
            mutation.Kind == MutationKind.Intercept ? EventOutcome.Blocked : EventOutcome.Allowed,
            EventSeverity.Warning, $"已执行：{mutation.Description}", null, id).ConfigureAwait(false);
        return new MutationOutcome(MutationDisposition.Applied, mode, id, null);
    }

    private async Task<MutationOutcome> FailWithoutRecordAsync(ISystemMutation mutation, FeatureMode mode, MutationContext context, string error)
    {
        await AppendEventAsync(mutation, mode, context, EventKinds.MutationFailed, EventOutcome.Failed,
            EventSeverity.Warning, $"执行失败：{mutation.Description}（{error}）", error).ConfigureAwait(false);
        return new MutationOutcome(MutationDisposition.Failed, mode, null, error);
    }

    private Task AppendEventAsync(
        ISystemMutation mutation,
        FeatureMode mode,
        MutationContext context,
        string kind,
        EventOutcome outcome,
        EventSeverity severity,
        string summary,
        string? error,
        long? recordId = null) =>
        AppendEventAsync(mutation.Feature, mutation.Kind, mutation.Subject, mode, context, kind, outcome, severity, summary, error, recordId);

    private Task AppendEventAsync(
        MutationRecord record,
        FeatureMode mode,
        MutationContext context,
        string kind,
        EventOutcome outcome,
        EventSeverity severity,
        string summary,
        string? error) =>
        AppendEventAsync(record.Feature, record.Kind, record.Subject, mode, context, kind, outcome, severity, summary, error, record.Id);

    // 事件写入失败只记录日志：审计失败不能改变闸门的结果
    private async Task AppendEventAsync(
        FeatureId feature,
        MutationKind mutationKind,
        string subject,
        FeatureMode mode,
        MutationContext context,
        string kind,
        EventOutcome outcome,
        EventSeverity severity,
        string summary,
        string? error,
        long? recordId)
    {
        var data = JsonSerializer.Serialize(new MutationEventData(recordId, mutationKind.ToString(), context.Trigger, error));
        var securityEvent = new SecurityEvent
        {
            OccurredAt = _timeProvider.GetUtcNow(),
            Category = EventCategories.Mutation,
            Kind = kind,
            Severity = severity,
            Feature = feature,
            EffectiveMode = mode,
            Outcome = outcome,
            Subject = subject,
            Summary = summary,
            DataJson = data,
            CorrelationId = context.CorrelationId,
            ActorSid = context.ActorSid,
        };

        try
        {
            await _events.AppendAsync([securityEvent], CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogEventWriteFailed(ex, kind);
        }
    }

    private async Task TryStoreAsync(Func<Task> action, long id)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogStoreFailed(ex, id);
        }
    }

    private static string Truncate(string message) =>
        message.Length <= MaxErrorLength ? message : message[..MaxErrorLength];

    [LoggerMessage(Level = LogLevel.Debug, Message = "Mutation skipped (feature {Feature} disabled): {Subject}")]
    private partial void LogSkipped(string feature, string subject);

    [LoggerMessage(Level = LogLevel.Error, Message = "Capturing undo information failed for feature {Feature}: {Subject}")]
    private partial void LogCaptureFailed(Exception exception, string feature, string subject);

    [LoggerMessage(Level = LogLevel.Error, Message = "Applying mutation {MutationId} failed for feature {Feature}")]
    private partial void LogApplyFailed(Exception exception, long mutationId, string feature);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reverting mutation {MutationId} failed")]
    private partial void LogRevertFailed(Exception exception, long mutationId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Mutation store operation failed (mutation {MutationId})")]
    private partial void LogStoreFailed(Exception exception, long? mutationId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing security event {Kind} failed")]
    private partial void LogEventWriteFailed(Exception exception, string kind);

    private sealed record MutationEventData(long? MutationId, string MutationKind, string Trigger, string? Error);
}
