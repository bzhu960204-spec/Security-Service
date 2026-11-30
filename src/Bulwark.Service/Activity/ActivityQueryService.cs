using Bulwark.Contracts;
using Bulwark.Core.Activity;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Activity;

/// <summary>
/// 行为日志的按需只读查询（ADR-0012 §4）。参数在这里完整校验；命令行的可见性在服务端按调用方处理，
/// 被隐藏的命令行不会离开服务进程。
/// </summary>
internal sealed class ActivityQueryService(IActivityStore store, ISysmonDetector detector)
{
    public async Task<SysmonStatusInfo> GetStatusAsync(CancellationToken cancellationToken) =>
        ActivityContractMapper.ToContract(await detector.DetectAsync(cancellationToken).ConfigureAwait(false));

    public async Task<ProcessActivityPage> QueryProcessesAsync(ActivityQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var filter = ToFilter(query);

        // 多取一条，用来判断是否还有下一页
        var loaded = await store.QueryProcessesAsync(filter, cancellationToken).ConfigureAwait(false);
        var items = loaded
            .Take(query.Limit)
            .Select(p => ActivityContractMapper.ToContract(p, CanSeeCommandLine(caller, p.UserName)))
            .ToList();
        return new ProcessActivityPage
        {
            Items = items,
            NextBeforeId = loaded.Count > query.Limit ? items[^1].Id : null,
        };
    }

    public async Task<NetworkActivityPage> QueryConnectionsAsync(ActivityQuery query, CancellationToken cancellationToken)
    {
        var filter = ToFilter(query);
        var loaded = await store.QueryConnectionsAsync(filter, cancellationToken).ConfigureAwait(false);
        var items = loaded.Take(query.Limit).Select(ActivityContractMapper.ToContract).ToList();
        return new NetworkActivityPage
        {
            Items = items,
            NextBeforeId = loaded.Count > query.Limit ? items[^1].Id : null,
        };
    }

    /// <summary>
    /// 已提权管理员和 SYSTEM 看到全部命令行；其他调用方只看到 user_name 与自己的用户名（域\名称）不区分大小写相同的记录。
    /// 用户名为 null 的记录（Sysmon 没有给出用户）只有管理员可见。
    /// </summary>
    internal static bool CanSeeCommandLine(CallerContext caller, string? owner) =>
        caller.IsElevatedAdministrator
        || caller.IsLocalSystem
        || (owner is not null && string.Equals(owner, caller.UserName, StringComparison.OrdinalIgnoreCase));

    private static ActivityFilter ToFilter(ActivityQuery? query)
    {
        if (query is null)
        {
            throw RpcErrors.InvalidArgument("缺少请求参数。");
        }

        // 超出范围不静默截断（M1 全局约定）
        if (query.Limit < 1 || query.Limit > ActivityQuery.MaxLimit)
        {
            throw RpcErrors.InvalidArgument($"每页数量必须在 1 到 {ActivityQuery.MaxLimit} 之间。");
        }

        if (query.BeforeId is < 1)
        {
            throw RpcErrors.InvalidArgument("分页位置不正确。");
        }

        if (query.ImageContains is { Length: > ActivityQuery.MaxImageContainsLength })
        {
            throw RpcErrors.InvalidArgument($"搜索内容不能超过 {ActivityQuery.MaxImageContainsLength} 个字符。");
        }

        if (query.From is { } from && query.To is { } to && from > to)
        {
            throw RpcErrors.InvalidArgument("开始时间不能晚于结束时间。");
        }

        var image = string.IsNullOrEmpty(query.ImageContains) ? null : query.ImageContains;
        return new ActivityFilter(query.From, query.To, image, query.BeforeId, query.Limit + 1);
    }
}
