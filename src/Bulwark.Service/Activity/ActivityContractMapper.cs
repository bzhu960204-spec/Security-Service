using Bulwark.Contracts;
using Bulwark.Core.Activity;

namespace Bulwark.Service.Activity;

internal static class ActivityContractMapper
{
    public static SysmonStatusInfo ToContract(SysmonStatus status)
    {
        var path = status.RecommendedConfigPath;
        return new SysmonStatusInfo
        {
            State = status.State switch
            {
                SysmonState.NotInstalled => SysmonStateValue.NotInstalled,
                SysmonState.Untrusted => SysmonStateValue.Untrusted,
                SysmonState.Stopped => SysmonStateValue.Stopped,
                SysmonState.Running => SysmonStateValue.Running,
                _ => throw new ArgumentOutOfRangeException(nameof(status), status.State, null),
            },
            Version = status.Version,
            Config = status.Config switch
            {
                SysmonConfigState.Recommended => SysmonConfigStateValue.Recommended,
                SysmonConfigState.Other => SysmonConfigStateValue.Other,
                SysmonConfigState.Unknown => SysmonConfigStateValue.Unknown,
                _ => throw new ArgumentOutOfRangeException(nameof(status), status.Config, null),
            },
            RecommendedConfigPath = path,
            InstallCommand = $"Sysmon64.exe -accepteula -i \"{path}\"",
            UpdateConfigCommand = $"Sysmon64.exe -c \"{path}\"",
        };
    }

    /// <param name="commandLineVisible">调用方是否有权查看这条记录的命令行（ADR-0012 §4）。</param>
    public static ProcessActivityInfo ToContract(ProcessActivity activity, bool commandLineVisible) => new()
    {
        Id = activity.Id,
        OccurredAt = activity.OccurredAt,
        ProcessId = activity.ProcessId,
        Image = activity.Image,
        CommandLine = commandLineVisible ? activity.CommandLine : null,
        CommandLineRedacted = !commandLineVisible,
        UserName = activity.UserName,
        IntegrityLevel = activity.IntegrityLevel,
        Company = activity.Company,
        Description = activity.Description,
        ParentImage = activity.ParentImage,
    };

    public static NetworkActivityInfo ToContract(NetworkActivity activity) => new()
    {
        Id = activity.Id,
        OccurredAt = activity.OccurredAt,
        ProcessId = activity.ProcessId,
        Image = activity.Image,
        UserName = activity.UserName,
        Protocol = activity.Protocol,
        Initiated = activity.Initiated,
        DestinationIp = activity.DestinationIp,
        DestinationHostname = activity.DestinationHostname,
        DestinationPort = activity.DestinationPort,
    };
}
