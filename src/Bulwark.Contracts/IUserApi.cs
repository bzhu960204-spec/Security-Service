namespace Bulwark.Contracts;

/// <summary>用户管道和管理员管道都暴露。只读，或只提交受限请求（ADR-0002 §3）。</summary>
public interface IUserApi
{
    Task<ServerInfo> GetServerInfoAsync(CancellationToken cancellationToken);

    Task<CallerInfo> WhoAmIAsync(CancellationToken cancellationToken);

    /// <summary>当前安全上限及每个来源（ADR-0004 §2）。</summary>
    Task<SafetyStatus> GetSafetyStatusAsync(CancellationToken cancellationToken);

    /// <summary>已登记的功能及其模式与运行状态（ADR-0009 §1）。</summary>
    Task<IReadOnlyList<FeatureInfo>> GetFeaturesAsync(CancellationToken cancellationToken);

    /// <summary>安全事件，按 id 倒序的键集分页。</summary>
    Task<EventPage> QueryEventsAsync(EventQueryRequest request, CancellationToken cancellationToken);

    /// <summary>From 之后的事件数量，按类别和严重级别统计。</summary>
    Task<EventStats> GetEventStatsAsync(EventStatsRequest request, CancellationToken cancellationToken);

    /// <summary>壁垒做过的系统改动，按 id 倒序的键集分页。</summary>
    Task<MutationPage> QueryMutationsAsync(MutationQueryRequest request, CancellationToken cancellationToken);

    /// <summary>最新的合规报告；从未运行过 → null（ADR-0010）。</summary>
    Task<ComplianceReportInfo?> GetComplianceReportAsync(CancellationToken cancellationToken);

    /// <summary>立即运行一次合规检查（只读、按需，不受功能模式限制）。30 秒内只能运行一次，否则 RateLimited。</summary>
    Task<ComplianceReportInfo> RunComplianceCheckAsync(CancellationToken cancellationToken);

    /// <summary>Defender 防护状态与壁垒发起的、正在进行的操作（只读、按需）。</summary>
    Task<DefenderStatusInfo> GetDefenderStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Defender 威胁记录，按检测时间倒序，最多 200 条（只读、按需）。
    /// 不含受影响的文件路径等资源：它们可能位于其他用户的私有目录中（ADR-0009 §6）。
    /// </summary>
    Task<IReadOnlyList<DefenderThreatInfo>> GetDefenderThreatsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 发起快速 / 全盘扫描（ADR-0009 §6 登记的 Operate 例外）：经改动闸门，立即返回，不等待扫描结束。
    /// 扫描进行中 → Conflict；距上一次被接受的扫描请求不足 1 分钟 → RateLimited。写审计事件。
    /// </summary>
    Task<MutationResult> StartDefenderScanAsync(StartDefenderScanRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// 更新病毒库（ADR-0009 §6 登记的 Operate 例外）：经改动闸门，立即返回。
    /// 更新进行中 → Conflict；距上一次被接受的更新请求不足 5 分钟 → RateLimited。写审计事件。
    /// </summary>
    Task<MutationResult> UpdateDefenderSignaturesAsync(CancellationToken cancellationToken);
    /// <summary>
    /// 整台机器（包括其他已登录用户）的自启动项及签名（ADR-0011 §1–§3）。按需只读，不受功能模式限制；
    /// 结果缓存 30 秒（ADR-0009 §1.1）。
    /// </summary>
    Task<AutostartListInfo> GetAutostartEntriesAsync(CancellationToken cancellationToken);

    /// <summary>最近几次开机的耗时（按需只读查询，ADR-0009 §1.1）。日志不可读 → Available == false，不抛出。</summary>
    Task<BootPerformanceInfo> GetBootPerformanceAsync(BootPerformanceRequest request, CancellationToken cancellationToken);

    /// <summary>Sysmon 是否安装、运行，配置是否为推荐配置（ADR-0012 §1，按需只读）。</summary>
    Task<SysmonStatusInfo> GetSysmonStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 行为日志：进程启动记录，按 id 倒序的键集分页（ADR-0012 §4）。命令行只对已提权管理员、SYSTEM 和记录所属用户本人可见；
    /// 其他记录的 CommandLine 为 null、CommandLineRedacted 为 true。
    /// </summary>
    Task<ProcessActivityPage> QueryProcessActivityAsync(ActivityQuery query, CancellationToken cancellationToken);

    /// <summary>行为日志：网络连接记录，按 id 倒序的键集分页（ADR-0012 §4）。</summary>
    Task<NetworkActivityPage> QueryNetworkActivityAsync(ActivityQuery query, CancellationToken cancellationToken);
}
