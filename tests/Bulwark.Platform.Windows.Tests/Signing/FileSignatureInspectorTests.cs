using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Signing;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Signing;

public sealed class FileSignatureInspectorTests
{
    private static string Notepad => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe");

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_Notepad_SignedByMicrosoft()
    {
        var signature = new FileSignatureInspector().Inspect(Notepad);

        Assert.Equal(SignatureStatus.Signed, signature.Status);
        Assert.True(signature.IsMicrosoft, $"Publisher: {signature.Publisher}");
        Assert.False(string.IsNullOrEmpty(signature.Publisher));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_SameFileTwice_ReturnsCachedResult()
    {
        var inspector = new FileSignatureInspector();

        Assert.Same(inspector.Inspect(Notepad), inspector.Inspect(Notepad));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_TextFileRenamedToExe_Unsigned()
    {
        using var temp = TempDirectory.Create();
        var text = Path.Combine(temp.Path, "readme.txt");
        File.WriteAllText(text, "not a program");
        var exe = Path.Combine(temp.Path, "fake.exe");
        File.Copy(text, exe);

        var signature = new FileSignatureInspector().Inspect(exe);

        Assert.Equal(new SignatureInfo(SignatureStatus.Unsigned, null, false), signature);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public void Inspect_MissingFile_FileNotFound()
    {
        using var temp = TempDirectory.Create();

        var signature = new FileSignatureInspector().Inspect(Path.Combine(temp.Path, "missing.exe"));

        Assert.Equal(SignatureStatus.FileNotFound, signature.Status);
        Assert.False(signature.IsMicrosoft);
    }

    [Theory]
    [InlineData("Microsoft Windows", "8F43288AD272F3103B6FB1428485EA3014C0BCFE", true)]
    [InlineData("Microsoft Corporation", "cdd4eeae6000ac7f40c3802c171e30148030c072", true)]
    [InlineData("Microsoft Windows Publisher", "3B1EFD3A66EA28B16697394703A72CA340A05BD5", true)]
    [InlineData("Microsoft Corporation", "0000000000000000000000000000000000000000", false)]
    [InlineData("Microsoft Corp.", "8F43288AD272F3103B6FB1428485EA3014C0BCFE", false)]
    [InlineData("microsoft windows", "8F43288AD272F3103B6FB1428485EA3014C0BCFE", false)]
    [InlineData(null, "8F43288AD272F3103B6FB1428485EA3014C0BCFE", false)]
    [InlineData("Microsoft Windows", null, false)]
    public void IsMicrosoftSigner_RequiresBothRootAndPublisher(string? publisher, string? root, bool expected) =>
        Assert.Equal(expected, FileSignatureInspector.IsMicrosoftSigner(publisher, root));
}
