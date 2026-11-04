using Bulwark.Testing;

namespace Bulwark.ContractsGen.Tests;

public sealed class ContractsGenAppTests
{
    private static int Run(out string stdout, out string stderr, Func<IReadOnlyCollection<Type>>? types, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = ContractsGenApp.Run(args, output, error, types);
        stdout = output.ToString();
        stderr = error.ToString();
        return exitCode;
    }

    [Fact]
    public void Run_OutPath_WritesFileAndReturnsZero()
    {
        using var temp = TempDirectory.Create();
        var path = Path.Combine(temp.Path, "nested", "contracts.gen.ts");

        var exitCode = Run(out _, out _, null, "--out", path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.StartsWith(TypeScriptGenerator.Header, File.ReadAllText(path));
    }

    [Fact]
    public void Run_TwiceToDifferentFiles_ProducesIdenticalBytes()
    {
        using var temp = TempDirectory.Create();
        var first = Path.Combine(temp.Path, "a.ts");
        var second = Path.Combine(temp.Path, "b.ts");

        Run(out _, out _, null, "--out", first);
        Run(out _, out _, null, "--out", second);

        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
    }

    [Fact]
    public void Run_CheckAgainstFreshlyGeneratedFile_ReturnsZero()
    {
        using var temp = TempDirectory.Create();
        var path = Path.Combine(temp.Path, "contracts.gen.ts");
        Run(out _, out _, null, "--out", path);

        var exitCode = Run(out _, out var stderr, null, "--check", "--out", path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(string.Empty, stderr);
    }

    [Fact]
    public void Run_CheckAgainstFileWithCrLf_ReturnsZero()
    {
        using var temp = TempDirectory.Create();
        var path = Path.Combine(temp.Path, "contracts.gen.ts");
        Run(out _, out _, null, "--out", path);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\n", "\r\n", StringComparison.Ordinal));

        var exitCode = Run(out _, out _, null, "--check", "--out", path);

        Assert.Equal(ExitCodes.Success, exitCode);
    }

    [Fact]
    public void Run_CheckAgainstModifiedFile_ReturnsOneAndPrintsDifference()
    {
        using var temp = TempDirectory.Create();
        var path = Path.Combine(temp.Path, "contracts.gen.ts");
        Run(out _, out _, null, "--out", path);
        File.AppendAllText(path, "export const Tampered = 1;\n");

        var exitCode = Run(out _, out var stderr, null, "--check", "--out", path);

        Assert.Equal(ExitCodes.OutOfDate, exitCode);
        Assert.Contains("不一致", stderr);
        Assert.Contains("Tampered", stderr);
    }

    [Fact]
    public void Run_CheckAgainstMissingFile_ReturnsOne()
    {
        using var temp = TempDirectory.Create();

        var exitCode = Run(out _, out _, null, "--check", "--out", Path.Combine(temp.Path, "missing.ts"));

        Assert.Equal(ExitCodes.OutOfDate, exitCode);
    }

    [Fact]
    public void Run_UnsupportedType_ReturnsTwoAndNamesTypeAndProperty()
    {
        using var temp = TempDirectory.Create();
        var path = Path.Combine(temp.Path, "contracts.gen.ts");

        var exitCode = Run(out _, out var stderr, () => [typeof(UnsupportedDateTime)], "--out", path);

        Assert.Equal(ExitCodes.UnsupportedType, exitCode);
        Assert.Contains("UnsupportedDateTime.Value", stderr);
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("--check")]
    [InlineData("--out")]
    [InlineData("--unknown --out x.ts")]
    public void Run_InvalidArguments_ReturnsUsageError(string commandLine)
    {
        var args = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var exitCode = Run(out _, out var stderr, null, args);

        Assert.Equal(ExitCodes.Usage, exitCode);
        Assert.Contains("用法", stderr);
    }

    [Fact]
    public void CommittedFile_Always_MatchesContracts()
    {
        var root = FindRepositoryRoot();

        var exitCode = Run(out _, out var stderr, null, "--check", "--out", Path.Combine(root, "ui", "src", "api", "contracts.gen.ts"));

        Assert.True(exitCode == ExitCodes.Success, stderr);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Bulwark.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Cannot locate repository root.");
    }
}
