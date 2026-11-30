namespace Bulwark.Core.Compliance.Facts;

/// <summary>一个防火墙配置文件。<paramref name="Name"/> 为 <c>Domain</c> / <c>Private</c> / <c>Public</c>；“未配置”按开启处理。</summary>
public sealed record FirewallProfileFact(string Name, bool Enabled, string? DefaultInboundAction);
