namespace Bulwark.Core.Events;

/// <summary>功能观察到的事件的缓冲发布（ADR-0009 §2.1）。审计和改动事件不得经过它。</summary>
public interface IEventPublisher
{
    /// <summary>不阻塞、不抛出异常。返回 false 表示队列已满、事件被丢弃。</summary>
    bool TryPublish(SecurityEvent securityEvent);
}
