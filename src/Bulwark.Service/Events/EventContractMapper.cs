using Bulwark.Contracts;
using Bulwark.Core.Events;

namespace Bulwark.Service.Events;

/// <summary>Core 事件模型与 Contracts DTO 的映射。不输出 DataJson、ActorSid（ADR-0003 已知限制）。未知值按最严格处理。</summary>
internal static class EventContractMapper
{
    public static SecurityEventInfo ToContract(SecurityEvent securityEvent) => new()
    {
        Id = securityEvent.Id,
        OccurredAt = securityEvent.OccurredAt,
        Category = securityEvent.Category,
        Kind = securityEvent.Kind,
        Severity = ToContract(securityEvent.Severity),
        Feature = securityEvent.Feature?.Value,
        Outcome = ToContract(securityEvent.Outcome),
        Subject = securityEvent.Subject,
        Summary = securityEvent.Summary,
        CorrelationId = securityEvent.CorrelationId,
    };

    public static EventStats ToContract(EventCounts counts) => new()
    {
        Total = counts.Total,
        ByCategory = counts.ByCategory,
        Info = counts.BySeverity.GetValueOrDefault(EventSeverity.Info),
        Warning = counts.BySeverity.GetValueOrDefault(EventSeverity.Warning),
        Critical = counts.BySeverity.GetValueOrDefault(EventSeverity.Critical),
    };

    public static EventSeverityLevel ToContract(EventSeverity severity) => severity switch
    {
        EventSeverity.Info => EventSeverityLevel.Info,
        EventSeverity.Warning => EventSeverityLevel.Warning,
        EventSeverity.Critical => EventSeverityLevel.Critical,
        // 未知级别按最高处理，宁可多提醒
        _ => EventSeverityLevel.Critical,
    };

    /// <summary>调用方必须先用 Enum.IsDefined 校验。</summary>
    public static EventSeverity ToCore(EventSeverityLevel severity) => severity switch
    {
        EventSeverityLevel.Info => EventSeverity.Info,
        EventSeverityLevel.Warning => EventSeverity.Warning,
        // 用作“最低级别”过滤条件：未知值按最高处理，只会少返回、不会多返回
        _ => EventSeverity.Critical,
    };

    public static EventOutcomeValue ToContract(EventOutcome outcome) => outcome switch
    {
        EventOutcome.Observed => EventOutcomeValue.Observed,
        EventOutcome.Allowed => EventOutcomeValue.Allowed,
        EventOutcome.Blocked => EventOutcomeValue.Blocked,
        EventOutcome.Simulated => EventOutcomeValue.Simulated,
        EventOutcome.Reverted => EventOutcomeValue.Reverted,
        EventOutcome.Failed => EventOutcomeValue.Failed,
        _ => EventOutcomeValue.Failed,
    };
}
