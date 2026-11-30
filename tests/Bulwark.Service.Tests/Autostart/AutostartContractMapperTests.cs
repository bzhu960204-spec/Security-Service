using Bulwark.Contracts;
using Bulwark.Core.Autostart;
using Bulwark.Service.Autostart;

namespace Bulwark.Service.Tests.Autostart;

public sealed class AutostartContractMapperTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";

    private static AutostartEntry Entry(string? imagePath, SignatureInfo? signature, AutostartScope scope = AutostartScope.Machine) => new()
    {
        Key = "k",
        Kind = AutostartKind.StartupFolder,
        Scope = scope,
        UserSid = scope == AutostartScope.User ? Sid : null,
        Location = @"C:\Startup",
        Name = "a.lnk",
        Command = @"C:\a.exe",
        ImagePath = imagePath,
        Enabled = false,
        Signature = signature,
        Detail = "说明",
    };

    [Fact]
    public void ToContract_SignedUserEntry_MapsAllFieldsAndResolvesUserOnce()
    {
        var lookups = 0;
        var snapshot = new AutostartSnapshot(
            new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
            [Entry(@"C:\a.exe", new SignatureInfo(SignatureStatus.Signed, "Microsoft Windows", true), AutostartScope.User)],
            [new AutostartSourceError(AutostartKind.RegistryRun, AutostartScope.User, Sid, "无法读取该用户的注册表")]);

        var list = AutostartContractMapper.ToContract(snapshot, sid =>
        {
            lookups++;
            return @"PC\alice";
        });

        var entry = Assert.Single(list.Entries);
        Assert.Equal(AutostartKindValue.StartupFolder, entry.Kind);
        Assert.Equal(AutostartScopeValue.User, entry.Scope);
        Assert.Equal(@"PC\alice", entry.UserName);
        Assert.Equal(SignatureStatusValue.Signed, entry.SignatureStatus);
        Assert.Equal("Microsoft Windows", entry.Publisher);
        Assert.True(entry.IsMicrosoft);
        Assert.False(entry.Enabled);
        Assert.Equal("说明", entry.Detail);
        var error = Assert.Single(list.Errors);
        Assert.Equal(AutostartKindValue.RegistryRun, error.Kind);
        Assert.Equal(@"PC\alice", error.UserName);
        Assert.Equal(1, lookups);
    }

    [Fact]
    public void ToContract_NoImagePath_SignatureUnknownAndNoUserName()
    {
        var info = AutostartContractMapper.ToContract(Entry(null, null), null);

        Assert.Equal(SignatureStatusValue.Unknown, info.SignatureStatus);
        Assert.False(info.IsMicrosoft);
        Assert.Null(info.Publisher);
        Assert.Null(info.UserName);
        Assert.Null(info.ImagePath);
    }

    [Theory]
    [InlineData(SignatureStatus.Unsigned, SignatureStatusValue.Unsigned)]
    [InlineData(SignatureStatus.Invalid, SignatureStatusValue.Invalid)]
    [InlineData(SignatureStatus.FileNotFound, SignatureStatusValue.FileNotFound)]
    [InlineData(SignatureStatus.Unknown, SignatureStatusValue.Unknown)]
    public void ToContract_SignatureStatus_Mapped(SignatureStatus status, SignatureStatusValue expected) =>
        Assert.Equal(expected, AutostartContractMapper.ToContract(Entry(@"C:\a.exe", new SignatureInfo(status, null, false)), null).SignatureStatus);

    [Fact]
    public void ToContract_EveryKind_HasContractValue()
    {
        foreach (var kind in Enum.GetValues<AutostartKind>())
        {
            Assert.Equal(kind.ToString(), AutostartContractMapper.ToContract(kind).ToString());
        }
    }
}
