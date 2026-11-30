namespace Bulwark.Core.Autostart;

/// <summary>采集系统中所有自启动项（只读）。单个位置失败记入 Errors，除取消外不抛出异常。</summary>
public interface IAutostartCollector
{
    Task<AutostartSnapshot> CollectAsync(CancellationToken cancellationToken);
}
