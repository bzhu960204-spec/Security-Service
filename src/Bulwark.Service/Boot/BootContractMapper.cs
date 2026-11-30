using Bulwark.Contracts;
using Bulwark.Core.Boot;

namespace Bulwark.Service.Boot;

internal static class BootContractMapper
{
    public static BootRecordInfo ToContract(BootRecord record) => new()
    {
        BootStartedAt = record.BootStartedAt,
        BootTimeMs = record.BootTimeMs,
        MainPathBootTimeMs = record.MainPathBootTimeMs,
        PostBootTimeMs = record.PostBootTimeMs,
        Degradations = [.. record.Degradations.Select(ToContract)],
    };

    public static BootDegradationInfo ToContract(BootDegradation degradation) => new()
    {
        Kind = degradation.Kind switch
        {
            BootDegradationKind.Application => BootDegradationKindValue.Application,
            BootDegradationKind.Driver => BootDegradationKindValue.Driver,
            BootDegradationKind.Service => BootDegradationKindValue.Service,
            _ => BootDegradationKindValue.Other,
        },
        Name = degradation.Name,
        FriendlyName = degradation.FriendlyName,
        TotalTimeMs = degradation.TotalTimeMs,
        DegradationTimeMs = degradation.DegradationTimeMs,
    };
}
