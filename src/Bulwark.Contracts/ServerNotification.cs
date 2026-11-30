namespace Bulwark.Contracts;

/// <summary>不包含任何业务数据（ADR-0002 §4）。</summary>
public sealed record ServerNotification
{
    public required NotificationTopic Topic { get; init; }

    /// <summary>仅 EventsAppended：本批最高严重级别。</summary>
    public EventSeverityLevel? MaxSeverity { get; init; }
}
