using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Ipc;
using Bulwark.Service.Ipc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class PipeSecurityFactoryTests
{
    private const PipeAccessRights ClientRights = PipeAccessRights.ReadWrite;

    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Network = new(WellKnownSidType.NetworkSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier AuthenticatedUsers = new(WellKnownSidType.AuthenticatedUserSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);

    public static TheoryData<PipeChannel, bool> AllCombinations => new()
    {
        { PipeChannel.User, false },
        { PipeChannel.Admin, false },
        { PipeChannel.User, true },
        { PipeChannel.Admin, true },
    };

    private static SecurityIdentifier CurrentUser
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User ?? throw new InvalidOperationException("No user SID");
        }
    }

    // .NET 会给每条 Allow 规则自动加上 Synchronize，比较时统一忽略这一位
    private static string Ace(AccessControlType type, SecurityIdentifier sid, PipeAccessRights rights) =>
        $"{type} {sid.Value} {(int)(rights & ~PipeAccessRights.Synchronize):x}";

    private static string[] Rules(PipeSecurity security) =>
        security.GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .Select(r => Ace(r.AccessControlType, (SecurityIdentifier)r.IdentityReference, r.PipeAccessRights))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] Expected(params string[] aces) => [.. aces.Order(StringComparer.Ordinal)];

    private static (PipeSecurity Security, SecurityIdentifier Service) Create(PipeChannel channel, bool development)
    {
        var service = development ? CurrentUser : LocalSystem;
        return (PipeSecurityFactory.Create(channel, development, service), service);
    }

    [Fact]
    public void Create_UserPipeProduction_MatchesAdr0003Table()
    {
        var (security, _) = Create(PipeChannel.User, development: false);

        Assert.Equal(
            Expected(
                Ace(AccessControlType.Deny, Network, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, LocalSystem, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, Administrators, ClientRights),
                Ace(AccessControlType.Allow, AuthenticatedUsers, ClientRights)),
            Rules(security));
    }

    [Fact]
    public void Create_AdminPipeProduction_MatchesAdr0003Table()
    {
        var (security, _) = Create(PipeChannel.Admin, development: false);

        Assert.Equal(
            Expected(
                Ace(AccessControlType.Deny, Network, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, LocalSystem, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, Administrators, ClientRights)),
            Rules(security));
    }

    [Fact]
    public void Create_UserPipeDevelopment_MatchesAdr0003Table()
    {
        var (security, service) = Create(PipeChannel.User, development: true);

        Assert.Equal(
            Expected(
                Ace(AccessControlType.Deny, Network, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, service, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, AuthenticatedUsers, ClientRights)),
            Rules(security));
    }

    [Fact]
    public void Create_AdminPipeDevelopment_CurrentUserOnlyGetsCreateNewInstance()
    {
        var (security, service) = Create(PipeChannel.Admin, development: true);

        Assert.Equal(
            Expected(
                Ace(AccessControlType.Deny, Network, PipeAccessRights.FullControl),
                Ace(AccessControlType.Allow, service, PipeAccessRights.CreateNewInstance),
                Ace(AccessControlType.Allow, Administrators, ClientRights)),
            Rules(security));
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void Create_Always_OnlyServiceIdentityAllowsCreateNewInstance(PipeChannel channel, bool development)
    {
        var (security, service) = Create(channel, development);

        var offenders = security.GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow
                && (SecurityIdentifier)r.IdentityReference != service
                && r.PipeAccessRights.HasFlag(PipeAccessRights.CreateNewInstance))
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void Create_Always_DeniesNetworkEverything(PipeChannel channel, bool development)
    {
        var (security, _) = Create(channel, development);

        Assert.Contains(Ace(AccessControlType.Deny, Network, PipeAccessRights.FullControl), Rules(security));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_AdminPipe_HasNoBroadAllowRules(bool development)
    {
        var (security, _) = Create(PipeChannel.Admin, development);

        var broad = new[] { AuthenticatedUsers, Users, Everyone };
        var offenders = security.GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow && broad.Contains((SecurityIdentifier)r.IdentityReference))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Create_ProductionWithNonSystemIdentity_Throws() =>
        Assert.Throws<ArgumentException>(() => PipeSecurityFactory.Create(PipeChannel.User, development: false, CurrentUser));
}
