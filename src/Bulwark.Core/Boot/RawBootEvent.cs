namespace Bulwark.Core.Boot;

/// <summary>从日志读出的一条 Diagnostics-Performance 事件（尚未分组）。Fields 只包含有值的字段。</summary>
public sealed record RawBootEvent(
    int EventId,
    DateTimeOffset TimeCreated,
    IReadOnlyDictionary<string, object> Fields);
