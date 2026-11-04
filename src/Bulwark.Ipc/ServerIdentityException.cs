namespace Bulwark.Ipc;

/// <summary>服务端身份校验失败（疑似伪造的壁垒服务，ADR-0003 §5）。消息说明是哪一项校验失败。</summary>
public sealed class ServerIdentityException : Exception
{
    public ServerIdentityException(string message)
        : base(message)
    {
    }

    public ServerIdentityException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
