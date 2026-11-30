namespace Bulwark.Platform.Windows.Diagnostics;

/// <summary>Windows 事件日志来源的创建与删除（需要已提权）。</summary>
public interface IEventLogSourceManager
{
    Task<bool> SourceExistsAsync(string source, CancellationToken cancellationToken);

    Task CreateSourceAsync(string source, string logName, CancellationToken cancellationToken);

    Task DeleteSourceAsync(string source, CancellationToken cancellationToken);
}
