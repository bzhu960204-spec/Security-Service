namespace Bulwark.Core.Defender;

/// <summary>在后台运行耗时操作；同一时间只允许一个扫描、一个更新。</summary>
public interface IDefenderOperationRunner
{
    DefenderOperationState? CurrentScan { get; }

    DefenderOperationState? CurrentUpdate { get; }

    /// <summary>启动后台任务后立即返回；已有同类操作在进行 → <see cref="InvalidOperationException"/>。</summary>
    void Start(DefenderOperation operation, string? customPath, string trigger);
}
