using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Defender;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Service.Ipc;
using Bulwark.Service.Safety;

using Microsoft.Extensions.Logging;

using ContractScanKind = Bulwark.Contracts.DefenderScanKind;
using CoreScanKind = Bulwark.Core.Defender.DefenderScanKind;

namespace Bulwark.Service.Defender;

/// <summary>
/// Defender 的 RPC 实现，供 <see cref="UserApiTarget"/> / <see cref="AdminApiTarget"/> 调用（T1.2）。
/// 扫描与更新是 ADR-0009 §6 登记的 Operate 例外：经改动闸门执行、有频率限制、写审计事件。
/// 频率限制按“上一次请求被接受”的时刻计算，与检查在同一把锁内完成，并发请求不会同时通过。
/// </summary>
internal sealed partial class DefenderApi(
    IDefenderClient client,
    IDefenderOperationRunner runner,
    IMutationGate gate,
    ILocalDirectoryInspector directories,
    IEventStore events,
    ICorrelationContext correlation,
    TimeProvider timeProvider,
    ILogger<DefenderApi> logger)
{
    internal static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan UpdateInterval = TimeSpan.FromMinutes(5);

    internal const string ScanStartedText = "已开始扫描";
    internal const string UpdateStartedText = "已开始更新病毒库";
    internal const string SkippedText = "壁垒已完全禁用，未执行";
    internal const string SimulatedText = "只记录模式：没有真正执行";
    internal const string ScanConflictText = "已有扫描正在进行，请等扫描结束后再试。";
    internal const string UpdateConflictText = "病毒库正在更新，请等更新结束后再试。";

    private const string Trigger = "user";
    private const string FailedResult = "Failed";
    private const string ConflictResult = "Conflict";

    private readonly Lock _sync = new();
    private long? _lastScanAccepted;
    private long? _lastUpdateAccepted;

    public async Task<DefenderStatusInfo> GetStatusAsync(CancellationToken cancellationToken)
    {
        var status = await client.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return DefenderContractMapper.ToContract(status, runner.CurrentScan, runner.CurrentUpdate);
    }

    /// <summary>用户管道：不含资源（文件路径、URL）的威胁记录（ADR-0009 §6）。</summary>
    public async Task<IReadOnlyList<DefenderThreatInfo>> GetThreatsAsync(CancellationToken cancellationToken)
    {
        var threats = await client.GetThreatsAsync(cancellationToken).ConfigureAwait(false);
        return [.. threats.Select(DefenderContractMapper.ToContract)];
    }

    /// <summary>管理员管道：完整的威胁记录（含资源），写审计事件。</summary>
    public async Task<IReadOnlyList<DefenderThreatDetailInfo>> GetThreatDetailsAsync(CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        IReadOnlyList<DefenderThreatDetailInfo>? result = null;
        try
        {
            var threats = await client.GetThreatsAsync(cancellationToken).ConfigureAwait(false);
            result = [.. threats.Select(DefenderContractMapper.ToDetailContract)];
            return result;
        }
        finally
        {
            await AuditAsync(
                caller,
                EventKinds.AdminGetDefenderThreatDetails,
                $"管理员 {caller.UserName} 查看了 Defender 威胁详情",
                new { caller.UserName, caller.ProcessId, Count = result?.Count, Result = result is null ? FailedResult : "Succeeded" })
                .ConfigureAwait(false);
        }
    }

    /// <summary>用户管道：快速 / 全盘扫描。</summary>
    public async Task<MutationResult> StartScanAsync(CallerContext caller, ContractScanKind kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!Enum.IsDefined(kind))
        {
            throw RpcErrors.InvalidArgument("未知的扫描类型。");
        }

        Accept(isUpdate: false, ref _lastScanAccepted, ScanInterval);

        var coreKind = DefenderContractMapper.ToCore(kind);
        MutationResult? result = null;
        try
        {
            result = await ExecuteAsync(new DefenderScanMutation(coreKind, null, runner, Trigger), caller, ScanStartedText, cancellationToken)
                .ConfigureAwait(false);
            return result;
        }
        finally
        {
            await AuditAsync(
                caller,
                EventKinds.UserStartDefenderScan,
                $"用户 {caller.UserName} 发起了 Defender {(coreKind == CoreScanKind.Quick ? "快速扫描" : "全盘扫描")}",
                new { caller.UserName, caller.ProcessId, Kind = kind.ToString(), Result = result?.Disposition.ToString() ?? FailedResult })
                .ConfigureAwait(false);
        }
    }

    /// <summary>用户管道：更新病毒库。</summary>
    public async Task<MutationResult> UpdateSignaturesAsync(CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        Accept(isUpdate: true, ref _lastUpdateAccepted, UpdateInterval);

        MutationResult? result = null;
        try
        {
            result = await ExecuteAsync(new DefenderSignatureUpdateMutation(runner, Trigger), caller, UpdateStartedText, cancellationToken)
                .ConfigureAwait(false);
            return result;
        }
        finally
        {
            await AuditAsync(
                caller,
                EventKinds.UserUpdateDefenderSignatures,
                $"用户 {caller.UserName} 请求更新 Defender 病毒库",
                new { caller.UserName, caller.ProcessId, Result = result?.Disposition.ToString() ?? FailedResult })
                .ConfigureAwait(false);
        }
    }

    /// <summary>管理员管道：自定义路径扫描。路径按服务视角重新校验；管理员请求不受频率限制，但同一时间只能有一个扫描。</summary>
    public async Task<MutationResult> StartCustomScanAsync(CallerContext caller, string? path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var validated = CustomScanPathValidator.Validate(path, directories);
        var resultText = FailedResult;
        try
        {
            lock (_sync)
            {
                if (runner.CurrentScan is not null)
                {
                    resultText = ConflictResult;
                    throw RpcErrors.Conflict(ScanConflictText);
                }
            }

            var result = await ExecuteAsync(
                new DefenderScanMutation(CoreScanKind.Custom, validated, runner, Trigger),
                caller,
                ScanStartedText,
                cancellationToken).ConfigureAwait(false);
            resultText = result.Disposition.ToString();
            return result;
        }
        finally
        {
            await AuditAsync(
                caller,
                EventKinds.AdminStartDefenderCustomScan,
                $"管理员 {caller.UserName} 发起了 Defender 自定义扫描",
                new { caller.UserName, caller.ProcessId, Path = validated, Result = resultText })
                .ConfigureAwait(false);
        }
    }

    // 检查与记录在同一把锁内：并发的两个请求只有一个能通过
    private void Accept(bool isUpdate, ref long? lastAccepted, TimeSpan interval)
    {
        lock (_sync)
        {
            if (isUpdate ? runner.CurrentUpdate is not null : runner.CurrentScan is not null)
            {
                throw RpcErrors.Conflict(isUpdate ? UpdateConflictText : ScanConflictText);
            }

            if (lastAccepted is { } last && timeProvider.GetElapsedTime(last) < interval)
            {
                throw RpcErrors.RateLimited();
            }

            lastAccepted = timeProvider.GetTimestamp();
        }
    }

    private async Task<MutationResult> ExecuteAsync(ISystemMutation mutation, CallerContext caller, string appliedText, CancellationToken cancellationToken)
    {
        var correlationId = correlation.CurrentCorrelationId;
        var outcome = await gate.ExecuteAsync(mutation, new MutationContext(correlationId, caller.UserSid, Trigger), cancellationToken)
            .ConfigureAwait(false);
        return new MutationResult
        {
            Disposition = SafetyContractMapper.ToContract(outcome.Disposition),
            MutationId = outcome.MutationRecordId,
            Message = outcome.Disposition switch
            {
                MutationDisposition.Applied => appliedText,
                MutationDisposition.Simulated => SimulatedText,
                MutationDisposition.Skipped => SkippedText,
                _ => WithCorrelation(outcome.Error ?? "执行失败", correlationId),
            },
        };
    }

    private static string WithCorrelation(string message, string? correlationId) =>
        correlationId is null ? message : $"{message}（关联 ID：{correlationId}）";

    // 审计直接写入存储，不经过缓冲发布器；写入失败只记录日志，不改变请求的结果（ADR-0007 §6、ADR-0009 §2.1）
    private async Task AuditAsync(CallerContext caller, string kind, string summary, object data)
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
                    Severity = EventSeverity.Info,
                    Feature = DefenderFeatureIds.Actions,
                    Outcome = EventOutcome.Observed,
                    Summary = summary,
                    DataJson = JsonSerializer.Serialize(data),
                    CorrelationId = correlation.CurrentCorrelationId,
                    ActorSid = caller.UserSid,
                },
            ], CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogAuditFailed(ex, kind);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the {Kind} audit event")]
    private partial void LogAuditFailed(Exception exception, string kind);
}
