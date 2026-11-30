using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core;
using Bulwark.Core.Diagnostics;
using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Service.Activity;
using Bulwark.Service.Autostart;
using Bulwark.Service.Boot;
using Bulwark.Service.Compliance;
using Bulwark.Service.Defender;
using Bulwark.Service.Events;
using Bulwark.Service.Features;
using Bulwark.Service.Safety;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Ipc;

/// <summary>
/// 用户接口：只读，以及 ADR-0009 §6 登记的 Operate 请求（发起扫描、更新病毒库，经闸门、限频、写审计）。
/// 参数在服务端完整校验（ADR-0006 §6）；不返回 DataJson、ActorSid 和原始异常消息。
/// </summary>
internal sealed partial class UserApiTarget(
    CallerContext caller,
    IHostEnvironment environment,
    ServiceClock clock,
    SafetyRuntime safety,
    DataRootStatus dataRoot,
    FeatureRegistry features,
    FeatureSupervisor supervisor,
    IEventStore events,
    IMutationStore mutations,
    ComplianceService compliance,
    DefenderApi defender,
    AutostartQueryService autostart,
    BootQueryService boot,
    ActivityQueryService activity,
    ICorrelationContext correlation,
    TimeProvider timeProvider,
    ILogger<UserApiTarget> logger) : IUserApi
{
    public Task<ServerInfo> GetServerInfoAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ServerInfo
        {
            ProductVersion = ProductInfo.Version,
            ApiVersion = ApiInfo.Version,
            Environment = environment.EnvironmentName,
            StartedAtUtc = clock.StartedAtUtc,
            UptimeSeconds = (long)clock.Uptime.TotalSeconds,
        });

    public Task<CallerInfo> WhoAmIAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CallerInfo
        {
            UserName = caller.UserName,
            UserSid = caller.UserSid,
            IsElevatedAdministrator = caller.IsElevatedAdministrator,
            IsLocalSystem = caller.IsLocalSystem,
            ProcessId = caller.ProcessId,
            Channel = caller.Channel.ToString(),
        });

    public Task<SafetyStatus> GetSafetyStatusAsync(CancellationToken cancellationToken) =>
        Task.FromResult(SafetyContractMapper.ToContract(safety.State.Current, safety.Panic.IsInProgress, dataRoot.Degraded));

    public Task<IReadOnlyList<FeatureInfo>> GetFeaturesAsync(CancellationToken cancellationToken)
    {
        var result = new List<FeatureInfo>();
        foreach (var status in supervisor.GetStatuses())
        {
            if (features.Find(status.Id) is { } descriptor)
            {
                result.Add(FeatureContractMapper.ToContract(status, descriptor));
            }
        }

        return Task.FromResult<IReadOnlyList<FeatureInfo>>(result);
    }

    public async Task<EventPage> QueryEventsAsync(EventQueryRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        ValidateLimit(request.Limit, EventQueryRequest.MaxLimit);
        ValidateBeforeId(request.BeforeId);
        if (request.Category is not null && !EventCategories.IsKnown(request.Category))
        {
            throw RpcErrors.InvalidArgument("未知的事件类别。");
        }

        if (request.MinSeverity is { } severity && !Enum.IsDefined(severity))
        {
            throw RpcErrors.InvalidArgument("未知的严重级别。");
        }

        if (request.From is { } from && request.To is { } to && from > to)
        {
            throw RpcErrors.InvalidArgument("开始时间不能晚于结束时间。");
        }

        // 多取一条，用来判断是否还有下一页
        var loaded = await events.QueryAsync(
            new EventQuery
            {
                From = request.From,
                To = request.To,
                Category = request.Category,
                MinSeverity = request.MinSeverity is { } min ? EventContractMapper.ToCore(min) : null,
                BeforeId = request.BeforeId,
                Limit = request.Limit + 1,
            },
            cancellationToken);

        var items = loaded.Take(request.Limit).Select(EventContractMapper.ToContract).ToList();
        return new EventPage
        {
            Items = items,
            NextBeforeId = loaded.Count > request.Limit ? items[^1].Id : null,
        };
    }

    public async Task<EventStats> GetEventStatsAsync(EventStatsRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        if (request.From < timeProvider.GetUtcNow().AddDays(-EventStatsRequest.MaxDaysBack))
        {
            throw RpcErrors.InvalidArgument($"统计起点不能早于 {EventStatsRequest.MaxDaysBack} 天前。");
        }

        var counts = await events.CountAsync(request.From, cancellationToken);
        return EventContractMapper.ToContract(counts);
    }

    public async Task<MutationPage> QueryMutationsAsync(MutationQueryRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        ValidateLimit(request.Limit, MutationQueryRequest.MaxLimit);
        ValidateBeforeId(request.BeforeId);

        var loaded = await mutations.QueryAsync(request.BeforeId, request.Limit + 1, cancellationToken);
        var items = loaded.Take(request.Limit).Select(SafetyContractMapper.ToContract).ToList();
        return new MutationPage
        {
            Items = items,
            NextBeforeId = loaded.Count > request.Limit ? items[^1].Id : null,
        };
    }

    public Task<ComplianceReportInfo?> GetComplianceReportAsync(CancellationToken cancellationToken) =>
        Task.FromResult(compliance.Latest is { } report ? ComplianceContractMapper.ToContract(report) : null);

    // 只读的按需操作，不属于 ADR-0009 §6 的 Operate 例外；查询较重，因此限频并写审计事件（T1.20 §3）
    public async Task<ComplianceReportInfo> RunComplianceCheckAsync(CancellationToken cancellationToken)
    {
        if (!compliance.TryBeginOnDemand())
        {
            throw RpcErrors.RateLimited();
        }

        await AuditRunComplianceCheckAsync();
        var report = await compliance.RunAsync("user", cancellationToken);
        return ComplianceContractMapper.ToContract(report);
    }

    public Task<DefenderStatusInfo> GetDefenderStatusAsync(CancellationToken cancellationToken) =>
        defender.GetStatusAsync(cancellationToken);

    public Task<IReadOnlyList<DefenderThreatInfo>> GetDefenderThreatsAsync(CancellationToken cancellationToken) =>
        defender.GetThreatsAsync(cancellationToken);

    public Task<MutationResult> StartDefenderScanAsync(StartDefenderScanRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        return defender.StartScanAsync(caller, request.Kind, cancellationToken);
    }

    public Task<MutationResult> UpdateDefenderSignaturesAsync(CancellationToken cancellationToken) =>
        defender.UpdateSignaturesAsync(caller, cancellationToken);

    public async Task<AutostartListInfo> GetAutostartEntriesAsync(CancellationToken cancellationToken)
    {
        var snapshot = await autostart.GetAsync(cancellationToken);
        return AutostartContractMapper.ToContract(snapshot, AccountNames.Resolve);
    }

    public Task<BootPerformanceInfo> GetBootPerformanceAsync(BootPerformanceRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        if (request.Count < BootPerformanceRequest.MinCount || request.Count > BootPerformanceRequest.MaxCount)
        {
            throw RpcErrors.InvalidArgument($"开机次数必须在 {BootPerformanceRequest.MinCount} 到 {BootPerformanceRequest.MaxCount} 之间。");
        }

        return boot.GetAsync(request.Count, cancellationToken);
    }

    public Task<SysmonStatusInfo> GetSysmonStatusAsync(CancellationToken cancellationToken) =>
        activity.GetStatusAsync(cancellationToken);

    // 命令行按调用方过滤（ADR-0012 §4）
    public Task<ProcessActivityPage> QueryProcessActivityAsync(ActivityQuery query, CancellationToken cancellationToken) =>
        activity.QueryProcessesAsync(query, caller, cancellationToken);

    public Task<NetworkActivityPage> QueryNetworkActivityAsync(ActivityQuery query, CancellationToken cancellationToken) =>
        activity.QueryConnectionsAsync(query, cancellationToken);

    private async Task AuditRunComplianceCheckAsync()
    {
        try
        {
            await events.AppendAsync(
            [
                new SecurityEvent
                {
                    OccurredAt = timeProvider.GetUtcNow(),
                    Category = EventCategories.Audit,
                    Kind = EventKinds.UserRunComplianceCheck,
                    Severity = EventSeverity.Info,
                    Feature = ComplianceFeatures.Check.Id,
                    Outcome = EventOutcome.Observed,
                    Summary = $"用户 {caller.UserName} 运行了合规检查",
                    DataJson = JsonSerializer.Serialize(new { caller.UserName, caller.ProcessId }),
                    CorrelationId = correlation.CurrentCorrelationId,
                    ActorSid = caller.UserSid,
                },
            ], CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogAuditFailed(ex, EventKinds.UserRunComplianceCheck);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the {Kind} audit event")]
    private partial void LogAuditFailed(Exception exception, string kind);

    // 超出范围不静默截断（M1 全局约定）
    private static void ValidateLimit(int limit, int max)
    {
        if (limit < 1 || limit > max)
        {
            throw RpcErrors.InvalidArgument($"每页数量必须在 1 到 {max} 之间。");
        }
    }

    private static void ValidateBeforeId(long? beforeId)
    {
        if (beforeId is < 1)
        {
            throw RpcErrors.InvalidArgument("分页位置不正确。");
        }
    }
}
