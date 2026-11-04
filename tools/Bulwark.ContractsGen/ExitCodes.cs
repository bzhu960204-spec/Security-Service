namespace Bulwark.ContractsGen;

internal static class ExitCodes
{
    public const int Success = 0;

    /// <summary>--check：生成结果与现有文件不一致。</summary>
    public const int OutOfDate = 1;

    /// <summary>遇到不支持的类型。</summary>
    public const int UnsupportedType = 2;

    /// <summary>命令行参数错误。</summary>
    public const int Usage = 64;
}
