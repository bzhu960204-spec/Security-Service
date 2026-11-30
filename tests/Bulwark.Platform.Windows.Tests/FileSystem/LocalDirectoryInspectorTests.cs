using Bulwark.Platform.Windows.FileSystem;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.FileSystem;

public sealed class LocalDirectoryInspectorTests
{
    [Theory]
    [InlineData(@"C:\Data", @"\\?\C:\Data", LocalDirectoryStatus.Local)]
    [InlineData(@"C:\data", @"\\?\C:\Data", LocalDirectoryStatus.Local)]
    [InlineData(@"C:\Data\", @"\\?\C:\Data", LocalDirectoryStatus.Local)]
    [InlineData(@"C:\", @"\\?\C:\", LocalDirectoryStatus.Local)]
    [InlineData(@"C:\Data", @"\\?\UNC\server\share\Data", LocalDirectoryStatus.NetworkLocation)]
    [InlineData(@"C:\Data", @"\\server\share\Data", LocalDirectoryStatus.NetworkLocation)]
    [InlineData(@"C:\Data", @"\\?\D:\Elsewhere", LocalDirectoryStatus.Redirected)]
    [InlineData(@"C:\PROGRA~1", @"\\?\C:\Program Files", LocalDirectoryStatus.Redirected)]
    [InlineData(@"C:\Data", @"C:\Data", LocalDirectoryStatus.Unsupported)]
    public void Classify_FinalPath_IsClassified(string path, string finalPath, LocalDirectoryStatus expected) =>
        Assert.Equal(expected, LocalDirectoryInspector.Classify(path, finalPath));

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_WindowsDirectory_IsLocal() =>
        Assert.Equal(LocalDirectoryStatus.Local, new LocalDirectoryInspector().Inspect(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_File_IsNotDirectory() =>
        Assert.Equal(LocalDirectoryStatus.NotDirectory, new LocalDirectoryInspector().Inspect(Path.Combine(Environment.SystemDirectory, "kernel32.dll")));

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_MissingDirectory_IsNotFound()
    {
        var missing = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "bulwark-missing-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(LocalDirectoryStatus.NotFound, new LocalDirectoryInspector().Inspect(missing));
    }

    // Windows 自带的目录联接（指向 C:\Users）：只读打开其属性
    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_SystemJunction_IsReparsePoint()
    {
        var junction = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Documents and Settings");
        if (!Directory.Exists(junction) || !File.GetAttributes(junction).HasFlag(FileAttributes.ReparsePoint))
        {
            Assert.Skip("This machine has no 'Documents and Settings' junction.");
        }

        Assert.Equal(LocalDirectoryStatus.ReparsePoint, new LocalDirectoryInspector().Inspect(junction));
    }
}
