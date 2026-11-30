namespace Bulwark.Core.Safety;

/// <summary>一个上限来源的评估结果。<paramref name="Ceiling"/> 为 null 表示该来源不存在或未生效。</summary>
public sealed record CeilingSourceResult(string Name, SafetyCeiling? Ceiling, string Detail);
