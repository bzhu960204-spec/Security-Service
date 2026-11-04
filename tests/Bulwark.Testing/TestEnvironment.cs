using System.Security.Principal;

using Xunit;

namespace Bulwark.Testing;

public static class TestEnvironment
{
    public static bool IsElevated { get; } = DetectElevation();

    public static void SkipUnlessElevated() => Assert.SkipUnless(IsElevated, "Requires elevation");

    public static void SkipIfElevated() => Assert.SkipWhen(IsElevated, "Requires a non-elevated process");

    private static bool DetectElevation()
    {
        // Testing 项目面向 net10.0（Core.Tests 等纯 net10.0 项目也要引用它），因此需要运行时平台判断
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
