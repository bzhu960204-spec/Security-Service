using Bulwark.Platform.Windows.Services;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Services;

public sealed class FileDeployerTests
{
    private readonly FileDeployer _deployer = new();

    [Fact]
    public async Task DeployAsync_FilesAndSubdirectories_AreCopied()
    {
        using var source = TempDirectory.Create();
        using var target = TempDirectory.Create();
        File.WriteAllText(Path.Combine(source.Path, "a.txt"), "a");
        Directory.CreateDirectory(Path.Combine(source.Path, "ui", "assets"));
        File.WriteAllText(Path.Combine(source.Path, "ui", "assets", "b.js"), "b");
        var destination = Path.Combine(target.Path, "Bulwark");

        await _deployer.DeployAsync(source.Path, destination, TestContext.Current.CancellationToken);

        Assert.Equal("a", File.ReadAllText(Path.Combine(destination, "a.txt")));
        Assert.Equal("b", File.ReadAllText(Path.Combine(destination, "ui", "assets", "b.js")));
    }

    [Fact]
    public async Task DeleteDirectoryAsync_MissingPath_DoesNothing()
    {
        using var root = TempDirectory.Create();

        await _deployer.DeleteDirectoryAsync(Path.Combine(root.Path, "missing"), TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(root.Path));
    }

    [Fact]
    public async Task DeleteDirectoryAsync_ReadOnlyFile_DeletesTree()
    {
        using var root = TempDirectory.Create();
        var tree = Path.Combine(root.Path, "tree");
        Directory.CreateDirectory(Path.Combine(tree, "sub"));
        var file = Path.Combine(tree, "sub", "f.txt");
        File.WriteAllText(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        await _deployer.DeleteDirectoryAsync(tree, TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(tree));
    }

    // 创建目录符号链接需要 SeCreateSymbolicLinkPrivilege（已提权）
    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task DeployAsync_SourceContainsLink_LinkIsNotFollowed()
    {
        TestEnvironment.SkipUnlessElevated();
        using var source = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        using var target = TempDirectory.Create();
        File.WriteAllText(Path.Combine(outside.Path, "secret.txt"), "secret");
        File.WriteAllText(Path.Combine(source.Path, "a.txt"), "a");
        Directory.CreateSymbolicLink(Path.Combine(source.Path, "link"), outside.Path);
        var destination = Path.Combine(target.Path, "Bulwark");

        await _deployer.DeployAsync(source.Path, destination, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(destination, "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(destination, "link")));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task DeployAsync_TargetIsLink_Throws()
    {
        TestEnvironment.SkipUnlessElevated();
        using var source = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        using var target = TempDirectory.Create();
        File.WriteAllText(Path.Combine(source.Path, "a.txt"), "a");
        var destination = Path.Combine(target.Path, "Bulwark");
        Directory.CreateSymbolicLink(destination, outside.Path);

        await Assert.ThrowsAsync<IOException>(() =>
            _deployer.DeployAsync(source.Path, destination, TestContext.Current.CancellationToken));

        Assert.Empty(Directory.EnumerateFileSystemEntries(outside.Path));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task DeleteDirectoryAsync_TreeContainsLink_DeletesLinkButNotTarget()
    {
        TestEnvironment.SkipUnlessElevated();
        using var root = TempDirectory.Create();
        using var outside = TempDirectory.Create();
        var outsideFile = Path.Combine(outside.Path, "keep.txt");
        File.WriteAllText(outsideFile, "keep");
        var tree = Path.Combine(root.Path, "tree");
        Directory.CreateDirectory(tree);
        Directory.CreateSymbolicLink(Path.Combine(tree, "link"), outside.Path);

        await _deployer.DeleteDirectoryAsync(tree, TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(tree));
        Assert.True(File.Exists(outsideFile));
    }
}
