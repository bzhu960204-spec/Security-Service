using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Service.Defender;
using Bulwark.Service.Features;
using Bulwark.Service.Safety;

using Microsoft.Extensions.Logging;

using CoreFeatureMode = Bulwark.Core.Safety.FeatureMode;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 管理员接口的实现；只能通过已授权的 <see cref="AdminCaller"/> 构造（ADR-0003 §4）。
/// 每个方法都写审计事件（ADR-0007 §6），审计事件和改动记录带本次调用的关联 ID（ADR-0009 §3）。
/// </summary>
internal sealed partial class AdminApiTarget(
    AdminCaller caller,
    SafetyRuntime safety,
    IEventStore events,
    IMutationStore mutations,
    FeatureRegistry features,
    IFeatureModeConfiguration featureModes,
    FeatureSupervisor supervisor,
    DefenderApi defender,
    ICorrelationContext correlation,
    TimeProvider timeProvider,
    ILogger<AdminApiTarget> logger) : IAdminApi
{
    private const int MaxFeatureIdLength = 64;
    private const string Succeeded = "succeeded";
    private const string Failed = "failed";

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

        var context = Caller.Context;
        var correlationId = correlation.CurrentCorrelationId;
        await AuditAsync(
            EventKinds.AdminPanic,
            EventSeverity.Critical,
            $"管理员 {context.UserName} 触发了紧急开关",
            new { context.UserName, context.ProcessId, Reason = request.Reason });

        // 同步阶段在 TriggerAsync 返回前完成；调用方取消只是不再等待，撤销照常继续（ADR-0004 §4）
        var task = safety.Panic.TriggerAsync(request.Reason, new MutationContext(correlationId, context.UserSid, "panic"));
        var outcome = await task.WaitAsync(cancellationToken);
        return SafetyContractMapper.ToContract(outcome);
    }

    public async Task SetFeatureModeAsync(SetFeatureModeRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        var (feature, descriptor) = RequireRegisteredFeature(request.Feature);
        if (!Enum.IsDefined(request.Mode))
        {
            throw RpcErrors.InvalidArgument("未知的功能模式。");
        }

        // 只修改配置模式：有效模式仍由安全上限夹取，设为 Enforce 不会提高上限（ADR-0009 §1.3）
        var mode = FeatureContractMapper.ToCore(request.Mode);
        var context = Caller.Context;
        var result = Failed;
        try
        {
            await featureModes.SetConfiguredAsync(feature, mode, context.UserSid, cancellationToken);
            result = Succeeded;
        }
        finally
        {
            await AuditAsync(
                EventKinds.AdminSetFeatureMode,
                EventSeverity.Info,
                $"管理员 {context.UserName} 将“{descriptor.DisplayName}”的模式设置为{DescribeMode(mode)}",
                new { context.UserName, context.ProcessId, Feature = feature.Value, Mode = request.Mode.ToString(), Result = result },
                feature);
        }
    }

    public async Task RestartFeatureAsync(FeatureRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        var (feature, descriptor) = RequireRegisteredFeature(request.Feature);
        if (safety.Modes.GetEffectiveMode(feature) == CoreFeatureMode.Disabled)
        {
            throw RpcErrors.FeatureDisabled("该功能当前已禁用，无法重新启动。");
        }

        var context = Caller.Context;
        var result = Failed;
        try
        {
            await supervisor.RestartAsync(feature, cancellationToken);
            result = Succeeded;
        }
        catch (InvalidOperationException)
        {
            // 检查之后有效模式刚好变为 Disabled（例如紧急开关）
            throw RpcErrors.FeatureDisabled("该功能当前已禁用，无法重新启动。");
        }
        finally
        {
            await AuditAsync(
                EventKinds.AdminRestartFeature,
                EventSeverity.Info,
                $"管理员 {context.UserName} 重新启动了“{descriptor.DisplayName}”",
                new { context.UserName, context.ProcessId, Feature = feature.Value, Result = result },
                feature);
        }
    }

    public async Task<MutationResult> RevertMutationAsync(RevertMutationRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        if (request.MutationId < 1)
        {
            throw RpcErrors.InvalidArgument("改动记录 ID 不正确。");
        }

        var record = await mutations.GetAsync(request.MutationId, cancellationToken)
            ?? throw RpcErrors.NotFound("找不到该改动记录。");

        var context = Caller.Context;
        var correlationId = correlation.CurrentCorrelationId;
        MutationResult? result = null;
        try
        {
            var outcome = await safety.Gate.RevertAsync(
                record.Id,
                new MutationContext(correlationId, context.UserSid, "user"),
                cancellationToken);
            result = new MutationResult
            {
                Disposition = SafetyContractMapper.ToContract(outcome.Disposition),
                MutationId = outcome.MutationRecordId ?? record.Id,
                Message = outcome.Disposition == MutationDisposition.Applied
                    ? "已撤销"
                    : WithCorrelation(outcome.Error ?? "撤销失败", correlationId),
            };
            return result;
        }
        finally
        {
            await AuditAsync(
                EventKinds.AdminRevertMutation,
                EventSeverity.Info,
                $"管理员 {context.UserName} 撤销改动：{record.Description}",
                new
                {
                    context.UserName,
                    context.ProcessId,
                    MutationId = record.Id,
                    Result = result?.Disposition.ToString() ?? Failed,
                },
                record.Feature);
        }
    }

    // 路径校验、闸门、审计（admin.startDefenderCustomScan）都在 DefenderApi 中
    public Task<MutationResult> StartDefenderCustomScanAsync(CustomScanRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        return defender.StartCustomScanAsync(Caller.Context, request.Path, cancellationToken);
    }

    // 完整威胁记录（含资源路径）只在管理员管道提供；审计（admin.getDefenderThreatDetails）在 DefenderApi 中
    public Task<IReadOnlyList<DefenderThreatDetailInfo>> GetDefenderThreatDetailsAsync(CancellationToken cancellationToken) =>
        defender.GetThreatDetailsAsync(Caller.Context, cancellationToken);

    private (FeatureId Id, FeatureDescriptor Descriptor) RequireRegisteredFeature(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxFeatureIdLength)
        {
            throw RpcErrors.InvalidArgument("功能 ID 格式不正确。");
        }

        FeatureId id;
        try
        {
            id = new FeatureId(value);
        }
        catch (ArgumentException)
        {
            throw RpcErrors.InvalidArgument("功能 ID 格式不正确。");
        }

        var descriptor = features.Find(id) ?? throw RpcErrors.NotFound("找不到该功能。");
        return (id, descriptor);
    }

    private static string WithCorrelation(string message, string? correlationId) =>
        correlationId is null ? message : $"{message}（关联 ID：{correlationId}）";

    private static string DescribeMode(CoreFeatureMode mode) => mode switch
    {
        CoreFeatureMode.Disabled => "“已禁用”",
        CoreFeatureMode.Audit => "“只记录”",
        CoreFeatureMode.Learn => "“学习”",
        CoreFeatureMode.Enforce => "“拦截”",
        _ => mode.ToString(),
    };

    // 审计写入失败只记录日志，不能阻止或改变管理员操作的结果（ADR-0007 §6）
    private async Task AuditAsync(string kind, EventSeverity severity, string summary, object data, FeatureId? feature = null)
    {
        try
        {
            await events.AppendAsync(
            [
                new SecurityEvent
                {
                    OccurredAt = timeProvider.GetUtcNow(),
                    Category = EventCategories.Audit,
                    Kind = kind,
                    Severity = severity,
                    Feature = feature,
                    Outcome = EventOutcome.Observed,
                    Summary = summary,
                    DataJson = JsonSerializer.Serialize(data),
                    CorrelationId = correlation.CurrentCorrelationId,
                    ActorSid = Caller.Context.UserSid,
                },
            ], CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogAuditFailed(ex, kind);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the {Kind} audit event")]
    private partial void LogAuditFailed(Exception exception, string kind);
}
