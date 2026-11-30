namespace Bulwark.Core.Autostart;

// 名称由 ADR-0011 §1 规定；Signed / Unsigned 是签名状态，不是整数类型名，CA1720 在这里是误报
#pragma warning disable CA1720
public enum SignatureStatus
{
    Signed,
    Unsigned,
    Invalid,
    FileNotFound,
    Unknown,
}
#pragma warning restore CA1720
