namespace Bulwark.Core.Activity;

/// <summary>只读检测 Sysmon 是否安装、是否为微软签名、是否运行、配置是否为推荐配置（ADR-0012 §1）。</summary>
public interface ISysmonDetector
{
    Task<SysmonStatus> DetectAsync(CancellationToken cancellationToken);
}
