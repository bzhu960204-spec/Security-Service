using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

using Bulwark.Contracts;

namespace Bulwark.Desktop.AdminCommands;

/// <summary>
/// 把界面的管理员命令请求翻译为固定的 bulwark-cli 参数列表（ADR-0009 §5.2）。
/// 只能构造白名单表中的命令；每个参数作为独立的一项返回，由调用方逐个加入 ArgumentList，绝不拼接命令行。
/// </summary>
internal static partial class AdminCommandBuilder
{
    public const int MaxIdentifierLength = 64;
    public const long MaxId = 9007199254740991; // 2^53 - 1：JavaScript 能精确表示的最大整数
    public const int MaxCustomScanPathLength = 260;

    internal const string PanicReason = "界面触发";

    /// <summary>
    /// 校验失败一律抛出 <see cref="ArgumentException"/>。
    /// customScanPath 只用于 DefenderCustomScan，且必须来自 Desktop 弹出的系统文件夹选择对话框，不能来自网页。
    /// </summary>
    public static IReadOnlyList<string> Build(AdminCommandRequest request, string? customScanPath)
    {
        ValidateRequest(request);

        if (request.Command != AdminCommand.DefenderCustomScan && customScanPath is not null)
        {
            throw new ArgumentException("Only DefenderCustomScan accepts a custom scan path.", nameof(customScanPath));
        }

        return request switch
        {
            { Command: AdminCommand.Panic } => ["panic", "--reason", PanicReason],
            { Command: AdminCommand.SetFeatureMode, Feature: { } feature, Mode: { } mode } => ["feature", "set-mode", feature, mode.ToString()],
            { Command: AdminCommand.RestartFeature, Feature: { } feature } => ["feature", "restart", feature],
            { Command: AdminCommand.DefenderCustomScan } => ["defender", "scan", "--custom", ValidateCustomScanPath(customScanPath)],
            { Command: AdminCommand.ComplianceFix, CheckId: { } checkId } => ["compliance", "fix", checkId],
            { Command: AdminCommand.RevertMutation, MutationId: { } mutationId } => ["mutation", "revert", FormatId(mutationId)],
            { Command: AdminCommand.AllowAutostartChange, ChangeId: { } changeId } => ["autostart", "allow", FormatId(changeId)],
            _ => throw new ArgumentException("Unknown admin command.", nameof(request)),
        };
    }

    /// <summary>只校验请求本身（不含自定义扫描路径）；DefenderCustomScan 在弹出对话框之前先调用它。</summary>
    public static void ValidateRequest(AdminCommandRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        switch (request.Command)
        {
            case AdminCommand.Panic:
            case AdminCommand.DefenderCustomScan:
                RequireOnly(request);
                break;
            case AdminCommand.SetFeatureMode:
                RequireOnly(request, feature: true, mode: true);
                RequireIdentifier(request.Feature, nameof(request.Feature));
                if (request.Mode is not { } mode || !Enum.IsDefined(mode))
                {
                    throw new ArgumentException("Unknown feature mode.", nameof(request));
                }

                break;
            case AdminCommand.RestartFeature:
                RequireOnly(request, feature: true);
                RequireIdentifier(request.Feature, nameof(request.Feature));
                break;
            case AdminCommand.ComplianceFix:
                RequireOnly(request, checkId: true);
                RequireIdentifier(request.CheckId, nameof(request.CheckId));
                break;
            case AdminCommand.RevertMutation:
                RequireOnly(request, mutationId: true);
                RequireId(request.MutationId, nameof(request.MutationId));
                break;
            case AdminCommand.AllowAutostartChange:
                RequireOnly(request, changeId: true);
                RequireId(request.ChangeId, nameof(request.ChangeId));
                break;
            default:
                throw new ArgumentException("Unknown admin command.", nameof(request));
        }
    }

    // 每个命令只允许它需要的字段：需要的字段必须有值，其他字段必须为 null
    private static void RequireOnly(
        AdminCommandRequest request,
        bool feature = false,
        bool mode = false,
        bool checkId = false,
        bool mutationId = false,
        bool changeId = false)
    {
        if ((request.Feature is not null) != feature
            || request.Mode.HasValue != mode
            || (request.CheckId is not null) != checkId
            || request.MutationId.HasValue != mutationId
            || request.ChangeId.HasValue != changeId)
        {
            throw new ArgumentException("The request must contain exactly the fields required by its command.", nameof(request));
        }
    }

    private static void RequireIdentifier(string? value, string name)
    {
        if (value is null || value.Length > MaxIdentifierLength || !IdentifierPattern().IsMatch(value))
        {
            throw new ArgumentException("The identifier has an invalid format.", name);
        }
    }

    private static void RequireId(long? value, string name)
    {
        if (value is not (>= 1 and <= MaxId))
        {
            throw new ArgumentOutOfRangeException(name, "The id is out of range.");
        }
    }

    private static string FormatId(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string ValidateCustomScanPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new ArgumentException("A custom scan path is required.", nameof(path));
        }

        // 只接受盘符开头的完整路径（C:\…）：拒绝 UNC、\\?\、\\.\，以及 GetFullPath 原样保留的 \??\ 对象命名空间路径
        if (path.Length > MaxCustomScanPathLength
            || path.Length < 3
            || !char.IsAsciiLetter(path[0])
            || path[1] != ':'
            || path[2] != '\\')
        {
            throw new ArgumentException("The custom scan path is not supported.", nameof(path));
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException("The custom scan path is invalid.", nameof(path), ex);
        }

        // 相对路径、含 .. 或 /、需要规范化的路径一律拒绝，而不是替用户改写
        if (!string.Equals(fullPath, path, StringComparison.Ordinal) || !Directory.Exists(path))
        {
            throw new ArgumentException("The custom scan path must be an existing, fully qualified directory.", nameof(path));
        }

        return path;
    }

    // 用 \z 而不是 $：.NET 中 $ 也匹配末尾换行之前的位置
    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9_-]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();
}
