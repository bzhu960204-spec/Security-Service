namespace Bulwark.Desktop.Services;

public sealed class ConnectionChangedEventArgs : EventArgs
{
    public ConnectionChangedEventArgs(bool connected, string? reason)
    {
        Connected = connected;
        Reason = reason;
    }

    public bool Connected { get; }

    /// <summary>未连接时的原因（中文，面向用户）；已连接时为 null。</summary>
    public string? Reason { get; }
}
