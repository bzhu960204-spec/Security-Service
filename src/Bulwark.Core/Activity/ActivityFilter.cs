namespace Bulwark.Core.Activity;

/// <summary>活动记录查询条件：按 id 倒序的键集分页（返回 id &lt; BeforeId）；ImageContains 为不区分大小写的子串匹配。</summary>
public sealed record ActivityFilter(DateTimeOffset? From, DateTimeOffset? To, string? ImageContains, long? BeforeId, int Limit);
