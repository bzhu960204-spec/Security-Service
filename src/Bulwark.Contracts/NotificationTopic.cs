namespace Bulwark.Contracts;

/// <summary>服务端推送的主题（ADR-0009 §4）。推送只是提示，客户端收到后重新查询。</summary>
public enum NotificationTopic
{
    /// <summary>新的安全事件已写入。</summary>
    EventsAppended,

    /// <summary>安全上限变化。</summary>
    SafetyChanged,

    /// <summary>功能模式或状态变化。</summary>
    FeaturesChanged,

    /// <summary>Defender 状态、扫描进度变化。</summary>
    DefenderChanged,

    /// <summary>合规结果更新。</summary>
    ComplianceChanged,

    /// <summary>自启动项或变化记录更新。</summary>
    AutostartChanged,
}
