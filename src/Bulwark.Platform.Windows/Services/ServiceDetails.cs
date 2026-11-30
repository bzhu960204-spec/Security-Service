namespace Bulwark.Platform.Windows.Services;

/// <summary>已安装服务的状态。</summary>
/// <param name="State">例如 <c>Running</c>、<c>Stopped</c>。</param>
/// <param name="StartType">例如 <c>Automatic</c>、<c>Manual</c>。</param>
/// <param name="BinaryPath">SCM 中登记的命令行（可能带引号）；读取失败时为 null。</param>
public sealed record ServiceDetails(string State, string StartType, string? BinaryPath);
