namespace Bulwark.Core.Retention;

/// <summary>数据保留任务（ADR-0009 §2.3），由 RetentionService 每天执行一次。</summary>
public interface IRetentionTask
{
    string Name { get; }

    /// <summary>返回删除的行数。</summary>
    Task<long> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
