using Bulwark.Ipc;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Tests.Ipc;

internal static class TestCallers
{
    public static CallerContext Create(
        PipeChannel channel = PipeChannel.User,
        bool elevated = false,
        bool system = false) => new()
        {
            ConnectionId = "conn-1",
            Channel = channel,
            UserSid = system ? "S-1-5-18" : "S-1-5-21-1-2-3-1001",
            UserName = system ? "NT AUTHORITY\\SYSTEM" : "TEST\\user",
            IsElevatedAdministrator = elevated,
            IsLocalSystem = system,
            ProcessId = 1234,
        };
}
