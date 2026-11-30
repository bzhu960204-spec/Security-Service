namespace Bulwark.Core.Defender;

public interface IDefenderClient
{
    Task<DefenderStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>按 DetectedAt 倒序，最多 200 条。</summary>
    Task<IReadOnlyList<DefenderThreat>> GetThreatsAsync(CancellationToken cancellationToken);

    /// <summary>阻塞直到 Defender 完成（可能数小时）。只能由 <see cref="DefenderOperationRunner"/> 在后台调用。</summary>
    Task RunScanAsync(DefenderScanKind kind, string? customPath, CancellationToken cancellationToken);

    /// <summary>阻塞直到更新完成。只能由 <see cref="DefenderOperationRunner"/> 在后台调用。</summary>
    Task RunSignatureUpdateAsync(CancellationToken cancellationToken);
}
