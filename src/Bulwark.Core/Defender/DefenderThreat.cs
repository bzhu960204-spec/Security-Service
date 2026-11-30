namespace Bulwark.Core.Defender;

public sealed record DefenderThreat
{
    public const int MaxResources = 20;

    /// <summary>MSFT_MpThreatDetection.ThreatID。</summary>
    public required long ThreatId { get; init; }

    /// <summary>MSFT_MpThreat.ThreatName（按 ThreatID 关联）。</summary>
    public required string ThreatName { get; init; }

    /// <summary>MSFT_MpThreat.SeverityID。</summary>
    public required int SeverityId { get; init; }

    /// <summary>MSFT_MpThreatDetection.InitialDetectionTime（UTC）。</summary>
    public required DateTimeOffset DetectedAt { get; init; }

    /// <summary>由 ThreatStatusID 翻译的中文。</summary>
    public string? ActionTaken { get; init; }

    /// <summary>MSFT_MpThreatDetection.Resources，最多 <see cref="MaxResources"/> 项。</summary>
    public required IReadOnlyList<string> Resources { get; init; }

    /// <summary>MSFT_MpThreat.IsActive。</summary>
    public required bool IsActive { get; init; }
}
