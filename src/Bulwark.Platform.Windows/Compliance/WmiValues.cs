using System.Globalization;
using System.Management;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>把 WMI 属性值转换为事实模型中的类型。只做类型转换，不做任何判断（ADR-0010 §2）。</summary>
internal static class WmiValues
{
    public static string? String(IReadOnlyDictionary<string, object?> values, string name) =>
        values.TryGetValue(name, out var value) && value is string text && text.Length > 0 ? text : null;

    public static bool? Bool(IReadOnlyDictionary<string, object?> values, string name) =>
        values.TryGetValue(name, out var value) && value is bool flag ? flag : null;

    /// <summary>属性不存在或不是布尔值时抛出：必需字段缺失说明读到的数据不可信，整组按不可用处理。</summary>
    public static bool RequiredBool(IReadOnlyDictionary<string, object?> values, string name) =>
        Bool(values, name) ?? throw new InvalidDataException($"WMI property {name} is missing or not a boolean.");

    public static int? Int(IReadOnlyDictionary<string, object?> values, string name) =>
        values.TryGetValue(name, out var value) && value is IConvertible and not string and not bool
            ? Convert.ToInt32(value, CultureInfo.InvariantCulture)
            : null;

    /// <summary>CIM DATETIME 字符串转为 UTC；为空或是 1601 年之前的占位值时返回 null。</summary>
    public static DateTimeOffset? DateTime(IReadOnlyDictionary<string, object?> values, string name)
    {
        if (String(values, name) is not { } text)
        {
            return null;
        }

        var local = ManagementDateTimeConverter.ToDateTime(text);
        return local.Year <= 1601 ? null : new DateTimeOffset(local).ToUniversalTime();
    }
}
