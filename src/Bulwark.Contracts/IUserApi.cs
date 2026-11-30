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
}
