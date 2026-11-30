using Bulwark.Contracts;
using Bulwark.Core.Autostart;

namespace Bulwark.Service.Autostart;

internal static class AutostartContractMapper
{
    /// <summary>resolveUserName：SID → 账户名（解析失败时返回 SID 本身）。</summary>
    public static AutostartListInfo ToContract(AutostartSnapshot snapshot, Func<string, string> resolveUserName)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(resolveUserName);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? UserName(string? sid)
        {
            if (sid is null)
            {
                return null;
            }

            if (!names.TryGetValue(sid, out var name))
            {
                name = resolveUserName(sid);
                names[sid] = name;
            }

            return name;
        }

        return new AutostartListInfo
        {
            CollectedAt = snapshot.CollectedAt,
            Entries = [.. snapshot.Entries.Select(e => ToContract(e, UserName(e.UserSid)))],
            Errors = [.. snapshot.Errors.Select(e => new AutostartSourceErrorInfo
            {
                Kind = ToContract(e.Kind),
                UserName = UserName(e.UserSid),
                Reason = e.Reason,
            })],
        };
    }

    public static AutostartEntryInfo ToContract(AutostartEntry entry, string? userName) => new()
    {
        Key = entry.Key,
        Kind = ToContract(entry.Kind),
        Scope = entry.Scope == AutostartScope.User ? AutostartScopeValue.User : AutostartScopeValue.Machine,
        UserName = userName,
        Location = entry.Location,
        Name = entry.Name,
        Command = entry.Command,
        ImagePath = entry.ImagePath,
        Enabled = entry.Enabled,
        SignatureStatus = entry is { ImagePath: not null, Signature: { } signature } ? ToContract(signature.Status) : SignatureStatusValue.Unknown,
        Publisher = entry.Signature?.Publisher,
        IsMicrosoft = entry.Signature?.IsMicrosoft ?? false,
        Detail = entry.Detail,
    };

    public static AutostartKindValue ToContract(AutostartKind kind) => kind switch
    {
        AutostartKind.RegistryRun => AutostartKindValue.RegistryRun,
        AutostartKind.RegistryRunOnce => AutostartKindValue.RegistryRunOnce,
        AutostartKind.PolicyRun => AutostartKindValue.PolicyRun,
        AutostartKind.StartupFolder => AutostartKindValue.StartupFolder,
        AutostartKind.Service => AutostartKindValue.Service,
        AutostartKind.Driver => AutostartKindValue.Driver,
        AutostartKind.ScheduledTask => AutostartKindValue.ScheduledTask,
        AutostartKind.Winlogon => AutostartKindValue.Winlogon,
        AutostartKind.ImageHijack => AutostartKindValue.ImageHijack,
        AutostartKind.AppInitDlls => AutostartKindValue.AppInitDlls,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static SignatureStatusValue ToContract(SignatureStatus status) => status switch
    {
        SignatureStatus.Signed => SignatureStatusValue.Signed,
        SignatureStatus.Unsigned => SignatureStatusValue.Unsigned,
        SignatureStatus.Invalid => SignatureStatusValue.Invalid,
        SignatureStatus.FileNotFound => SignatureStatusValue.FileNotFound,
        _ => SignatureStatusValue.Unknown,
    };
}
