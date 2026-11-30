using Bulwark.Core.Autostart;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>一个位置采集器的输出。每个位置（Kind + Scope + 用户）独立读取，失败只记入 Errors（ADR-0011 §2.3）。</summary>
internal sealed partial class AutostartSourceResult(ILogger logger)
{
    public List<AutostartEntry> Entries { get; } = [];

    public List<AutostartSourceError> Errors { get; } = [];

    public void Read(AutostartKind kind, AutostartScope scope, string? userSid, string failureReason, Action<List<AutostartEntry>> read) =>
        Read([kind], scope, userSid, failureReason, read);

    /// <summary>读取一个位置：成功则加入全部条目；任何异常（取消除外）→ 该位置的条目全部丢弃，记一条错误。</summary>
    public void Read(IReadOnlyList<AutostartKind> kinds, AutostartScope scope, string? userSid, string failureReason, Action<List<AutostartEntry>> read)
    {
        var buffer = new List<AutostartEntry>();
        try
        {
            read(buffer);
            Entries.AddRange(buffer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 位置边界（ADR-0011 §2.3）：一个位置失败不影响其他位置
            LogLocationFailed(ex, string.Join(",", kinds), scope);
            foreach (var kind in kinds)
            {
                Errors.Add(new AutostartSourceError(kind, scope, userSid, failureReason));
            }
        }
    }

    public void AddError(AutostartKind kind, AutostartScope scope, string? userSid, string reason) =>
        Errors.Add(new AutostartSourceError(kind, scope, userSid, reason));

    public static AutostartEntry Entry(
        AutostartKind kind,
        AutostartScope scope,
        string? userSid,
        string location,
        string name,
        string command,
        ResolvedImage? image,
        bool enabled,
        string? detail = null) => new()
        {
            Key = AutostartKey.Create(kind, scope, userSid, location, name),
            Kind = kind,
            Scope = scope,
            UserSid = scope == AutostartScope.User ? userSid : null,
            Location = location,
            Name = name,
            Command = command,
            ImagePath = image?.Path,
            IsScriptHost = image?.IsScriptHost ?? false,
            Enabled = enabled,
            Detail = detail,
        };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading autostart location {Kinds} ({Scope}) failed")]
    private partial void LogLocationFailed(Exception exception, string kinds, AutostartScope scope);
}
