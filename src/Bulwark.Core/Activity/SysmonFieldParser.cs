using System.Globalization;

namespace Bulwark.Core.Activity;

/// <summary>
/// Sysmon 事件字段 → 活动记录（ADR-0012 §2、§3）。纯函数：字段值按 <see cref="ProcessCreateFields"/> /
/// <see cref="NetworkConnectFields"/> 的顺序传入（事件日志给出的对象或字符串）。必需字段缺失或格式不对 → null，
/// 由调用方跳过该条事件并计数。
/// </summary>
public static class SysmonFieldParser
{
    public const int CommandLineMaxLength = 8192;
    public const int DefaultMaxLength = 1024;

    public const string UtcTimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>事件 1 读取的字段（EventData/Data 的 Name）。</summary>
    public static IReadOnlyList<string> ProcessCreateFields { get; } =
    [
        "UtcTime",
        "ProcessGuid",
        "ProcessId",
        "Image",
        "CommandLine",
        "CurrentDirectory",
        "User",
        "IntegrityLevel",
        "Hashes",
        "Company",
        "Description",
        "ParentProcessGuid",
        "ParentImage",
    ];

    /// <summary>事件 3 读取的字段（EventData/Data 的 Name）。</summary>
    public static IReadOnlyList<string> NetworkConnectFields { get; } =
    [
        "UtcTime",
        "ProcessGuid",
        "ProcessId",
        "Image",
        "User",
        "Protocol",
        "Initiated",
        "SourceIp",
        "SourcePort",
        "DestinationIp",
        "DestinationHostname",
        "DestinationPort",
    ];

    public static ProcessActivity? ParseProcessCreate(long recordId, IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < ProcessCreateFields.Count
            || !TryParseUtcTime(ToText(values[0]), out var occurredAt)
            || Required(values[1]) is not { } processGuid
            || !TryParseProcessId(values[2], out var processId)
            || Required(values[3]) is not { } image)
        {
            return null;
        }

        return new ProcessActivity
        {
            RecordId = recordId,
            OccurredAt = occurredAt,
            ProcessGuid = processGuid,
            ProcessId = processId,
            Image = image,
            CommandLine = Optional(values[4], CommandLineMaxLength),
            CurrentDirectory = Optional(values[5]),
            UserName = Optional(values[6]),
            IntegrityLevel = Optional(values[7]),
            Hashes = Optional(values[8]),
            Company = Optional(values[9]),
            Description = Optional(values[10]),
            ParentProcessGuid = Optional(values[11]),
            ParentImage = Optional(values[12]),
        };
    }

    public static NetworkActivity? ParseNetworkConnect(long recordId, IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < NetworkConnectFields.Count
            || !TryParseUtcTime(ToText(values[0]), out var occurredAt)
            || Required(values[1]) is not { } processGuid
            || !TryParseProcessId(values[2], out var processId)
            || Required(values[3]) is not { } image
            || Required(values[5]) is not { } protocol
            || !TryParseBool(values[6], out var initiated)
            || Required(values[7]) is not { } sourceIp
            || !TryParsePort(values[8], out var sourcePort)
            || Required(values[9]) is not { } destinationIp
            || !TryParsePort(values[11], out var destinationPort))
        {
            return null;
        }

        return new NetworkActivity
        {
            RecordId = recordId,
            OccurredAt = occurredAt,
            ProcessGuid = processGuid,
            ProcessId = processId,
            Image = image,
            UserName = Optional(values[4]),
            Protocol = protocol,
            Initiated = initiated,
            SourceIp = sourceIp,
            SourcePort = sourcePort,
            DestinationIp = destinationIp,
            DestinationHostname = Optional(values[10]),
            DestinationPort = destinationPort,
        };
    }

    /// <summary>Sysmon 的 UtcTime（yyyy-MM-dd HH:mm:ss.fff，UTC）。</summary>
    public static bool TryParseUtcTime(string? value, out DateTimeOffset result)
    {
        if (DateTime.TryParseExact(
            value,
            UtcTimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var time))
        {
            result = new DateTimeOffset(time, TimeSpan.Zero);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>true / false（不区分大小写）或事件日志给出的布尔值。</summary>
    public static bool TryParseBool(object? value, out bool result)
    {
        switch (value)
        {
            case bool b:
                result = b;
                return true;
            case string s when bool.TryParse(s.Trim(), out var parsed):
                result = parsed;
                return true;
            default:
                result = false;
                return false;
        }
    }

    /// <summary>0–65535。</summary>
    public static bool TryParsePort(object? value, out int result) =>
        TryParseInteger(value, 0, ushort.MaxValue, out result);

    /// <summary>超出 maxLength 时截断；null 原样返回。</summary>
    public static string? Truncate(string? value, int maxLength = DefaultMaxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        return value is not null && value.Length > maxLength ? value[..maxLength] : value;
    }

    private static bool TryParseProcessId(object? value, out int result) =>
        TryParseInteger(value, 0, int.MaxValue, out result);

    private static bool TryParseInteger(object? value, long min, long max, out int result)
    {
        long number;
        switch (value)
        {
            case byte or sbyte or short or ushort or int or uint or long:
                number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                break;
            case string s when long.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed):
                number = parsed;
                break;
            default:
                result = 0;
                return false;
        }

        if (number < min || number > max)
        {
            result = 0;
            return false;
        }

        result = (int)number;
        return true;
    }

    // GUID 用 Sysmon 的写法 {xxxxxxxx-...}；其他类型按不变区域性转为文本
    private static string? ToText(object? value) => value switch
    {
        null => null,
        string s => s,
        Guid guid => guid.ToString("B"),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private static string? Required(object? value) =>
        ToText(value) is { } text && !string.IsNullOrWhiteSpace(text) ? Truncate(text) : null;

    // Sysmon 用 "-" 表示没有值（例如没有版本信息的文件的 Company）
    private static string? Optional(object? value, int maxLength = DefaultMaxLength) =>
        ToText(value) is { } text && !string.IsNullOrWhiteSpace(text) && text != "-" ? Truncate(text, maxLength) : null;
}
