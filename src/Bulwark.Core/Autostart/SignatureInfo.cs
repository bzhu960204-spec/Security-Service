namespace Bulwark.Core.Autostart;

/// <summary>文件签名（ADR-0011 §3.3）。</summary>
/// <param name="Status">签名状态。</param>
/// <param name="Publisher">签名者证书的简单显示名。</param>
/// <param name="IsMicrosoft">签名有效，且根证书属于微软根证书列表，且签名者名称属于微软。</param>
public sealed record SignatureInfo(
    SignatureStatus Status,
    string? Publisher,
    bool IsMicrosoft);
