using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using Bulwark.Core.Safety;
using Bulwark.Platform.Windows.Safety;
using Bulwark.Platform.Windows.Security;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Safety;

public sealed class SafetyTrustTests
{
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- 普通权限即可运行 ----------

    [Fact]
    public void Inspect_FileCreatedByTestProcess_IsUntrusted()
    {
        // 未提权时所有者是当前用户；已提权（CI）时所有者是 Administrators，但当前用户在 DACL 中有写权限
        using var temp = TempDirectory.Create();
        var file = Path.Combine(temp.Path, "safety.json");
        File.WriteAllText(file, "{}");

        var result = TrustedPathInspector.Inspect(file, [temp.Path]);

        Assert.False(result.IsTrusted);
    }

    [Fact]
    public void Inspect_MissingDirectory_IsUntrusted()
    {
        using var temp = TempDirectory.Create();

        var result = TrustedPathInspector.Inspect(Path.Combine(temp.Path, "x", "safety.json"), [Path.Combine(temp.Path, "x")]);

        Assert.False(result.IsTrusted);
    }

    [Theory]
    [InlineData("GW")]
    [InlineData("GA")]
    public void InspectSecurity_GenericRightForUsers_IsUntrusted(string genericRight)
    {
        // FileSystemAccessRule 的构造函数不接受通用权限位，用 SDDL 构造与磁盘上相同的原始 ACE
        var security = new FileSecurity();
        security.SetSecurityDescriptorSddlForm($"O:BAD:(A;;FA;;;SY)(A;;FA;;;BA)(A;;{genericRight};;;BU)");

        Assert.False(TrustedPathInspector.InspectSecurity("safety.json", security).IsTrusted);
    }

    [Fact]
    public void InspectSecurity_UsersReadOnly_IsTrusted()
    {
        var security = HardenedFileSecurity();
        security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute, AccessControlType.Allow));

        Assert.True(TrustedPathInspector.InspectSecurity("safety.json", security).IsTrusted);
    }

    [Theory]
    [InlineData(FileSystemRights.WriteData)]
    [InlineData(FileSystemRights.AppendData)]
    [InlineData(FileSystemRights.WriteAttributes)]
    [InlineData(FileSystemRights.WriteExtendedAttributes)]
    [InlineData(FileSystemRights.Delete)]
    [InlineData(FileSystemRights.DeleteSubdirectoriesAndFiles)]
    [InlineData(FileSystemRights.ChangePermissions)]
    [InlineData(FileSystemRights.TakeOwnership)]
    public void InspectSecurity_AnyWriteRightForUsers_IsUntrusted(FileSystemRights rights)
    {
        var security = HardenedFileSecurity();
        security.AddAccessRule(new FileSystemAccessRule(Users, rights, AccessControlType.Allow));

        Assert.False(TrustedPathInspector.InspectSecurity("safety.json", security).IsTrusted);
    }

    [Fact]
    public void InspectSecurity_InheritOnlyWriteForUsers_IsTrusted()
    {
        var security = new DirectorySecurity();
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        security.AddAccessRule(new FileSystemAccessRule(
            Users, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.InheritOnly, AccessControlType.Allow));

        Assert.True(TrustedPathInspector.InspectSecurity("config", security).IsTrusted);
    }

    [Fact]
    public void InspectSecurity_OwnerIsUsers_IsUntrusted()
    {
        var security = new FileSecurity();
        security.SetOwner(Users);

        Assert.False(TrustedPathInspector.InspectSecurity("safety.json", security).IsTrusted);
    }

    [Fact]
    public void Read_NoFile_ReturnsNullWithoutFlags()
    {
        using var temp = TempDirectory.Create();

        var result = SafetyFileReader.Read(temp.Path);

        Assert.Null(result.Ceiling);
        Assert.False(result.IgnoredAsUntrusted);
        Assert.False(result.Invalid);
    }

    [Fact]
    public void Read_FileOwnedByCurrentUser_IgnoredAsUntrusted()
    {
        using var temp = TempDirectory.Create();
        var config = Directory.CreateDirectory(Path.Combine(temp.Path, "config")).FullName;
        File.WriteAllText(Path.Combine(config, "safety.json"), "{\"safetyCeiling\":\"Full\"}");

        var result = SafetyFileReader.Read(config);

        Assert.Null(result.Ceiling);
        Assert.True(result.IgnoredAsUntrusted);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"safetyCeiling\":\"Enforce\"}")]
    [InlineData("{\"safetyCeiling\":2}")]
    public void Parse_InvalidContent_TreatedAsMissing(string json)
    {
        var result = SafetyFileReader.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Null(result.Ceiling);
        Assert.True(result.Invalid);
    }

    [Theory]
    [InlineData("{\"safetyCeiling\":\"full\"}", SafetyCeiling.Full)]
    [InlineData("{\"SafetyCeiling\":\" ObserveOnly \"}", SafetyCeiling.ObserveOnly)]
    [InlineData("{\"safetyCeiling\":\"OFF\"}", SafetyCeiling.Off)]
    public void Parse_ValidContent_CaseInsensitive(string json, SafetyCeiling expected) =>
        Assert.Equal(expected, SafetyFileReader.Parse(Encoding.UTF8.GetBytes(json)).Ceiling);

    [Fact]
    public void DataRootCheck_DirectoryOwnedByCurrentUser_IsUntrustedAndNothingCreated()
    {
        using var temp = TempDirectory.Create();
        var root = Directory.CreateDirectory(Path.Combine(temp.Path, "Bulwark")).FullName;

        var result = DataRootTrustCheck.Check(root);

        Assert.False(result.IsTrusted);
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public void DataRootCheck_MissingRoot_IsUntrustedAndNotCreated()
    {
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");

        Assert.False(DataRootTrustCheck.Check(root).IsTrusted);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void PanicFlag_WriteExistsClear_RoundTrips()
    {
        using var temp = TempDirectory.Create();
        var flag = new PanicFlag(temp.Path);
        Assert.False(flag.Exists());

        flag.Write("原因", DateTimeOffset.UnixEpoch);

        Assert.True(flag.Exists());
        Assert.Contains("原因", File.ReadAllText(Path.Combine(temp.Path, PanicFlag.FileName)), StringComparison.Ordinal);
        flag.Write("第二次", DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain("第二次", File.ReadAllText(Path.Combine(temp.Path, PanicFlag.FileName)), StringComparison.Ordinal);
        flag.Clear();
        Assert.False(flag.Exists());
    }

    [Fact]
    public void Collector_ReadsEnvironmentAndFlag()
    {
        using var temp = TempDirectory.Create();
        var flag = new PanicFlag(temp.Path);
        flag.Write(null, DateTimeOffset.UnixEpoch);
        var environment = new DictionaryEnvironment(new()
        {
            [SafetyInputsCollector.CeilingVariable] = "Full",
            [SafetyInputsCollector.HostProfileVariable] = "company",
        });

        var collected = new SafetyInputsCollector(flag, environment).Collect(temp.Path, dataRootUntrusted: true);

        Assert.Equal("Full", collected.Inputs.EnvironmentCeilingRaw);
        Assert.Equal("company", collected.Inputs.HostProfileRaw);
        Assert.True(collected.Inputs.PanicFlagPresent);
        Assert.True(collected.Inputs.DataRootUntrusted);
        Assert.Null(collected.Inputs.TrustedFileCeiling);
        Assert.Equal(SafetyCeiling.Off, SafetyCeilingResolver.Resolve(collected.Inputs).Ceiling);
    }

    [Fact]
    public void UnreadableConfigDirectory_FailsTowardLowerCeilingInsteadOfThrowing()
    {
        // T0.11 R4：无法读取安全上限的输入时不能让服务启动失败，而是按更严格的结果处理（ADR-0006 §1）
        using var temp = TempDirectory.Create();
        using var current = WindowsIdentity.GetCurrent();
        var user = current.User ?? throw new InvalidOperationException("Current identity has no user SID.");
        // 创建时就带上“拒绝列出”：之后用 SetAccessControl 修改目录会向子项传播，而传播本身需要列出目录
        var directorySecurity = new DirectorySecurity();
        directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        directorySecurity.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.ListDirectory, AccessControlType.Deny));
        directorySecurity.AddAccessRule(new FileSystemAccessRule(
            user, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        var config = new DirectoryInfo(Path.Combine(temp.Path, "config"));
        config.Create(directorySecurity);
        var file = Path.Combine(config.FullName, SafetyFileReader.FileName);
        var flagFile = Path.Combine(config.FullName, PanicFlag.FileName);
        File.WriteAllText(file, "{\"safetyCeiling\":\"Full\"}");
        File.WriteAllText(flagFile, "x");
        // 父目录不允许列出，文件本身也不允许读属性：两条途径都读不到
        DenyReadAttributes(file, user);
        DenyReadAttributes(flagFile, user);
        var flag = new PanicFlag(config.FullName);
        try
        {
            var read = SafetyFileReader.Read(config.FullName);
            var flagExists = flag.Exists();
            var collected = new SafetyInputsCollector(flag, new DictionaryEnvironment([])).Collect(config.FullName, dataRootUntrusted: false);

            Assert.Null(read.Ceiling);
            Assert.True(read.IgnoredAsUntrusted);
            Assert.True(flagExists);
            Assert.Equal(SafetyCeiling.Off, SafetyCeilingResolver.Resolve(collected.Inputs).Ceiling);
        }
        finally
        {
            // 按完整路径删除不需要列出目录
            File.Delete(file);
            File.Delete(flagFile);
            config.Delete();
        }
    }

    // ---------- 需要已提权（只改动测试自己创建的临时目录） ----------

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task Read_HardenedTreeWithFull_IsTrustedThenUsersWriteMakesUntrusted()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");
        await new DataRootProvisioner().ProvisionAsync(root, Ct);
        var config = Path.Combine(root, "config");
        var file = Path.Combine(config, "safety.json");
        File.WriteAllText(file, "{\"safetyCeiling\":\"Full\"}");

        Assert.Equal(SafetyCeiling.Full, SafetyFileReader.Read(config).Ceiling);
        Assert.True(DataRootTrustCheck.Check(root).IsTrusted);

        var security = new FileInfo(file).GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.Write, AccessControlType.Allow));
        new FileInfo(file).SetAccessControl(security);

        var result = SafetyFileReader.Read(config);
        Assert.Null(result.Ceiling);
        Assert.True(result.IgnoredAsUntrusted);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task Inspect_InheritOnlyUsersWriteOnDirectory_StillTrusted()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");
        await new DataRootProvisioner().ProvisionAsync(root, Ct);
        var config = Path.Combine(root, "config");
        var file = Path.Combine(config, "safety.json");
        File.WriteAllText(file, "{\"safetyCeiling\":\"Full\"}");
        // 先写文件再给目录加只继承的 ACE：已有文件不受影响
        var directory = new DirectoryInfo(config);
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            Users, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.InheritOnly, AccessControlType.Allow));
        directory.SetAccessControl(security);
        var fileSecurity = new FileInfo(file).GetAccessControl();
        fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        new FileInfo(file).SetAccessControl(fileSecurity);

        Assert.True(TrustedPathInspector.Inspect(file, [config, root]).IsTrusted);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task DataRootCheck_SubdirectoryIsLink_IsUntrusted()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var root = Path.Combine(temp.Path, "Bulwark");
        await new DataRootProvisioner().ProvisionAsync(root, Ct);
        var data = Path.Combine(root, "data");
        Directory.Delete(data);
        Directory.CreateSymbolicLink(data, outside.Path);

        var result = DataRootTrustCheck.Check(root);

        Assert.False(result.IsTrusted);
        Assert.Contains("链接", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public void PanicFlag_ExistingLinkAtFlagPath_IsNotFollowed()
    {
        TestEnvironment.SkipUnlessElevated();
        using var temp = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var victim = Path.Combine(outside.Path, "victim.txt");
        File.WriteAllText(victim, "victim");
        File.CreateSymbolicLink(Path.Combine(temp.Path, PanicFlag.FileName), victim);
        var flag = new PanicFlag(temp.Path);

        flag.Write("x", DateTimeOffset.UnixEpoch);
        flag.Clear();

        Assert.Equal("victim", File.ReadAllText(victim));
        Assert.False(flag.Exists());
    }

    private static void DenyReadAttributes(string file, SecurityIdentifier user)
    {
        var info = new FileInfo(file);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.ReadAttributes, AccessControlType.Deny));
        info.SetAccessControl(security);
    }

    private static FileSecurity HardenedFileSecurity()
    {
        var security = new FileSecurity();
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private sealed class DictionaryEnvironment(Dictionary<string, string> values) : IEnvironmentReader
    {
        public string? GetVariable(string name) => values.TryGetValue(name, out var value) ? value : null;
    }
}
