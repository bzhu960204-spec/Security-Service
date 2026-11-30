using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Service.Safety;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Ipc;

/// <summary>管理员接口的实现；只能通过已授权的 <see cref="AdminCaller"/> 构造（ADR-0003 §4）。每个方法都写审计事件（ADR-0007 §6）。</summary>
internal sealed partial class AdminApiTarget(
    AdminCaller caller,
    SafetyRuntime safety,
    IEventStore events,
    TimeProvider timeProvider,
    ILogger<AdminApiTarget> logger) : IAdminApi
{
    public AdminCaller Caller { get; } = caller;

    public async Task<PanicResult> PanicAsync(PanicRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        if (request.Reason is { Length: > PanicRequest.MaxReasonLength })
        {
            throw RpcErrors.InvalidArgument($"原因最多 {PanicRequest.MaxReasonLength} 个字符。");
        }

        await AuditAsync(request.Reason);

        // 同步阶段在 TriggerAsync 返回前完成；调用方取消只是不再等待，撤销照常继续（ADR-0004 §4）
        var task = safety.Panic.TriggerAsync(request.Reason, new MutationContext(null, Caller.Context.UserSid, "panic"));
        var outcome = await task.WaitAsync(cancellationToken);
        return SafetyContractMapper.ToContract(outcome);
    }

    private async Task AuditAsync(string? reason)
    {
        var context = Caller.Context;
        try
        {
            await events.AppendAsync(
            [
                new SecurityEvent
                {
                    OccurredAt = timeProvider.GetUtcNow(),
                    Category = EventCategories.Audit,
                    Kind = EventKinds.AdminPanic,
                    Severity = EventSeverity.Critical,
                    Outcome = EventOutcome.Observed,
                    Summary = $"管理员 {context.UserName} 触发了紧急开关",
                    DataJson = JsonSerializer.Serialize(new { context.UserName, context.ProcessId, Reason = reason }),
                    ActorSid = context.UserSid,
                },
            ], CancellationToken.None);
        }
        catch (Exception ex)
        {
            // 审计写入失败不能阻止紧急开关
            LogAuditFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the admin.panic audit event")]
    private partial void LogAuditFailed(Exception exception);
}
