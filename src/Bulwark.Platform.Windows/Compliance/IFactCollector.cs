using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>读取一组合规事实。实现只读、同步阻塞亦可（由 <see cref="WindowsComplianceFactSource"/> 放到线程池并限时）。</summary>
internal interface IFactCollector<T>
    where T : class
{
    /// <summary>抛出异常时使用的中文原因，不包含异常消息，例如“无法读取 Defender 状态”。</summary>
    string FailureReason { get; }

    /// <summary>可以直接返回带原因的 Unavailable（例如“此系统不支持 BitLocker / 设备加密”）；其他失败抛出异常即可。</summary>
    Task<Fact<T>> CollectAsync(CancellationToken cancellationToken);
}
