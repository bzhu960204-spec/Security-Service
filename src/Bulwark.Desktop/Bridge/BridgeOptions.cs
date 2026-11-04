namespace Bulwark.Desktop.Bridge;

public sealed record BridgeOptions(string AllowedOrigin, int MaxMessageBytes = 64 * 1024);
