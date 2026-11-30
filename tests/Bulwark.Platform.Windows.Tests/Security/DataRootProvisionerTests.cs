using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Platform.Windows.Security;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Security;

/// <summary>
/// 只在已提权时运行（改动的只是测试自己创建的临时目录）。
/// 目录联接没有托管 API，这里用目录符号链接构造重解析点；被测代码对二者的处理相同（按 ReparsePoint 属性判断）。
/// </summary>
[Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
public sealed class DataRootProvisionerTests
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    private readonly DataRootProvisioner _provisioner = new();

    [Fact]
    public async Task ProvisionAsync_PreexistingUntrustedRoot_RefusesAndChangesNothing()
    {
        // T0.11 R2：不接管抢先创建的根目录（创建者可能留有 WRITE_DAC 句柄，或在检查与改写之间换成联接）
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");
        var config = Path.Combine(root, "config");
        Directory.CreateDirectory(config);
        var planted = Path.Combine(config, "safety.json");
        File.WriteAllText(planted, "{}");
        MakeUserOwnedAndUsersWritable(root);
        MakeUserOwnedAndUsersWritable(config);
        var rootBefore = Sddl(root);
        var configBefore = Sddl(config);
        var plantedBefore = FileSddl(planted);

        await Assert.ThrowsAsync<UntrustedDataRootException>(() => _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken));

        Assert.Equal(rootBefore, Sddl(root));
        Assert.Equal(configBefore, Sddl(config));
        Assert.Equal(plantedBefore, FileSddl(planted));
        Assert.Equal("config", Path.GetFileName(Assert.Single(Directory.EnumerateFileSystemEntries(root))));
    }

    [Fact]
    public async Task ProvisionAsync_TrustedRootWithUserWritableChildren_ChildrenReset()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");
        await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);
        var config = Path.Combine(root, "config");
        var nested = Directory.CreateDirectory(Path.Combine(root, "logs", "old")).FullName;
        var planted = Path.Combine(config, "safety.json");
        File.WriteAllText(planted, "{}");
        MakeUserOwnedAndUsersWritable(config);
        MakeUserOwnedAndUsersWritable(nested);

        var created = await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);

        Assert.False(created);
        AssertHardened(new DirectoryInfo(root).GetAccessControl());
        foreach (var name in DataRootProvisioner.SubdirectoryNames)
        {
            AssertHardened(new DirectoryInfo(Path.Combine(root, name)).GetAccessControl());
        }

        AssertHardened(new DirectoryInfo(nested).GetAccessControl());
        AssertHardened(new FileInfo(planted).GetAccessControl());
    }

    [Fact]
    public async Task ProvisionAsync_MissingRoot_CreatesHardenedTree()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");

        var created = await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);

        Assert.True(created);
        AssertHardened(new DirectoryInfo(root).GetAccessControl());
        Assert.All(DataRootProvisioner.SubdirectoryNames, name => Assert.True(Directory.Exists(Path.Combine(root, name))));
    }

    [Fact]
    public async Task ProvisionAsync_RootIsLink_LinkReplacedAndTargetUntouched()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var outsideFile = Path.Combine(outside.Path, "victim.txt");
        File.WriteAllText(outsideFile, "victim");
        var targetSddlBefore = Sddl(outside.Path);
        var fileSddlBefore = FileSddl(outsideFile);
        var root = Path.Combine(temp.Path, "Bulwark");
        Directory.CreateSymbolicLink(root, outside.Path);

        var created = await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);

        Assert.True(created);
        Assert.False(new DirectoryInfo(root).Attributes.HasFlag(FileAttributes.ReparsePoint));
        AssertHardened(new DirectoryInfo(root).GetAccessControl());
        Assert.Equal("victim.txt", Path.GetFileName(Assert.Single(Directory.EnumerateFileSystemEntries(outside.Path))));
        Assert.Equal(targetSddlBefore, Sddl(outside.Path));
        Assert.Equal(fileSddlBefore, FileSddl(outsideFile));
    }

    [Fact]
    public async Task ProvisionAsync_NestedLinks_LinksRemovedAndTargetsUntouched()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var outsideFile = Path.Combine(outside.Path, "victim.txt");
        File.WriteAllText(outsideFile, "victim");
        var targetSddlBefore = Sddl(outside.Path);
        var fileSddlBefore = FileSddl(outsideFile);
        var root = Path.Combine(temp.Path, "Bulwark");
        await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.Combine(root, "logs", "old"));
        var data = Path.Combine(root, "data");
        var deepLink = Path.Combine(root, "logs", "old", "link");
        Directory.Delete(data);
        Directory.CreateSymbolicLink(data, outside.Path);
        Directory.CreateSymbolicLink(deepLink, outside.Path);

        await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);

        Assert.False(new DirectoryInfo(data).Attributes.HasFlag(FileAttributes.ReparsePoint));
        AssertHardened(new DirectoryInfo(data).GetAccessControl());
        Assert.False(Path.Exists(deepLink));
        Assert.True(File.Exists(outsideFile));
        Assert.Equal(targetSddlBefore, Sddl(outside.Path));
        Assert.Equal(fileSddlBefore, FileSddl(outsideFile));
    }

    [Fact]
    public async Task ProvisionAsync_HardLinkToOutsideFile_LinkRemovedAndTargetAclUntouched()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var victim = Path.Combine(outside.Path, "victim.txt");
        File.WriteAllText(victim, "victim");
        var victimSddlBefore = FileSddl(victim);
        var root = Path.Combine(temp.Path, "Bulwark");
        await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);
        var link = Path.Combine(root, "config", "linked.txt");
        FileLinks.CreateHardLink(link, victim);

        await _provisioner.ProvisionAsync(root, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(link));
        Assert.Equal("victim", File.ReadAllText(victim));
        Assert.Equal(victimSddlBefore, FileSddl(victim));
    }

    private static void AssertHardened(FileSystemSecurity security)
    {
        Assert.Equal(Administrators, security.GetOwner(typeof(SecurityIdentifier)));
        Assert.True(security.AreAccessRulesProtected);
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToArray();
        Assert.Equal(2, rules.Length);
        Assert.All(rules, rule =>
        {
            Assert.False(rule.IsInherited);
            Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            Assert.Equal(FileSystemRights.FullControl, rule.FileSystemRights & FileSystemRights.FullControl);
        });
        Assert.Equal(
            new[] { Administrators, LocalSystem }.Select(s => s.Value).Order(),
            rules.Select(r => r.IdentityReference.Value).Order());
    }

    private static void MakeUserOwnedAndUsersWritable(string path)
    {
        var directory = new DirectoryInfo(path);
        var security = directory.GetAccessControl();
        using var current = WindowsIdentity.GetCurrent();
        security.SetOwner(current.User ?? throw new InvalidOperationException("Current identity has no user SID."));
        security.AddAccessRule(new FileSystemAccessRule(
            Users,
            FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        directory.SetAccessControl(security);
    }

    private static string Sddl(string directory) =>
        new DirectoryInfo(directory).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);

    private static string FileSddl(string file) =>
        new FileInfo(file).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
}
