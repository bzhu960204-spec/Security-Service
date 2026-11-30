using System.Security.Principal;

namespace Bulwark.Platform.Windows.Security;

public sealed class ElevationInfo : IElevationInfo
{
    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
