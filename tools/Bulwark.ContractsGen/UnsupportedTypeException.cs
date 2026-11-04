namespace Bulwark.ContractsGen;

/// <summary>生成器遇到映射表之外的类型：报错退出，而不是生成 any（ADR-0008 §7）。</summary>
internal sealed class UnsupportedTypeException : Exception
{
    public UnsupportedTypeException(string typeName, string? propertyName, Type unsupported)
        : base(CreateMessage(typeName, propertyName, unsupported))
    {
        TypeName = typeName;
        PropertyName = propertyName;
    }

    public string TypeName { get; }

    public string? PropertyName { get; }

    private static string CreateMessage(string typeName, string? propertyName, Type unsupported) =>
        propertyName is null
            ? $"不支持的类型：{typeName}（{unsupported.FullName}）"
            : $"不支持的类型：{typeName}.{propertyName}（{unsupported.FullName}）";
}
