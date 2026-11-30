using System.Globalization;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion。</summary>
internal sealed class OsFactCollector : IFactCollector<OsFacts>
{
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public string FailureReason => "无法读取 Windows 版本信息";

    public Task<Fact<OsFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        using var key = LocalMachineRegistry.OpenKey(KeyPath)
            ?? throw new InvalidDataException("The CurrentVersion key is missing.");
        var edition = key.GetValue("EditionID") as string
            ?? throw new InvalidDataException("EditionID is missing.");
        var build = key.GetValue("CurrentBuildNumber") as string
            ?? throw new InvalidDataException("CurrentBuildNumber is missing.");

        return Task.FromResult(Fact<OsFacts>.Of(new OsFacts
        {
            EditionId = edition,
            BuildNumber = int.Parse(build, NumberStyles.None, CultureInfo.InvariantCulture),
            DisplayVersion = key.GetValue("DisplayVersion") as string,
        }));
    }
}
