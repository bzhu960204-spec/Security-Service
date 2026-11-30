namespace Bulwark.Contracts;

// 名称由 T1.7 卡片规定；Signed / Unsigned 是签名状态，不是整数类型名，CA1720 在这里是误报
#pragma warning disable CA1720
public enum SignatureStatusValue
{
    Signed,
    Unsigned,
    Invalid,
    FileNotFound,
    Unknown,
}
#pragma warning restore CA1720
