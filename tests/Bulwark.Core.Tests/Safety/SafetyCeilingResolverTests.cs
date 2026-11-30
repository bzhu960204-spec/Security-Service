using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

public sealed class SafetyCeilingResolverTests
{
    private static readonly string[] AllSourceNames =
    [
        SafetySourceNames.Baseline,
        SafetySourceNames.TrustedFile,
        SafetySourceNames.EnvironmentVariable,
        SafetySourceNames.HostProfile,
        SafetySourceNames.PanicFlag,
        SafetySourceNames.RuntimePanic,
        SafetySourceNames.UntrustedDataRoot,
    ];

    private static SafetyCeiling Resolve(SafetyInputs inputs) => SafetyCeilingResolver.Resolve(inputs).Ceiling;

    private static SafetyCeiling? SourceCeiling(SafetyResolution resolution, string name) =>
        resolution.Sources.Single(s => s.Name == name).Ceiling;

    [Fact]
    public void Resolve_NoInputs_IsObserveOnlyFromBaseline()
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs());

        Assert.Equal(SafetyCeiling.ObserveOnly, resolution.Ceiling);
        Assert.Equal(SafetyCeiling.ObserveOnly, SourceCeiling(resolution, SafetySourceNames.Baseline));
        Assert.All(resolution.Sources.Where(s => s.Name != SafetySourceNames.Baseline), s => Assert.Null(s.Ceiling));
    }

    [Theory]
    [InlineData(SafetyCeiling.Off)]
    [InlineData(SafetyCeiling.ObserveOnly)]
    [InlineData(SafetyCeiling.Full)]
    public void Resolve_TrustedFileOnly_UsesFileValueAndReplacesBaseline(SafetyCeiling fileValue)
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = fileValue });

        Assert.Equal(fileValue, resolution.Ceiling);
        Assert.Null(SourceCeiling(resolution, SafetySourceNames.Baseline));
    }

    [Theory]
    [InlineData("Off", SafetyCeiling.Off)]
    [InlineData("  observeonly ", SafetyCeiling.ObserveOnly)]
    [InlineData("FULL", SafetyCeiling.Full)]
    public void Resolve_EnvironmentVariable_ParsedCaseInsensitively(string raw, SafetyCeiling expected)
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, EnvironmentCeilingRaw = raw });

        Assert.Equal(expected, resolution.Ceiling);
        Assert.Equal(expected, SourceCeiling(resolution, SafetySourceNames.EnvironmentVariable));
    }

    [Fact]
    public void Resolve_TrustedFileFullAndEnvironmentOff_IsOff() =>
        Assert.Equal(SafetyCeiling.Off, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, EnvironmentCeilingRaw = "Off" }));

    [Fact]
    public void Resolve_TrustedFileFullOnCompanyHost_IsObserveOnly() =>
        Assert.Equal(SafetyCeiling.ObserveOnly, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, HostProfileRaw = "Company" }));

    [Fact]
    public void Resolve_EnvironmentFullWithoutFile_CannotRaiseAboveObserveOnly() =>
        Assert.Equal(SafetyCeiling.ObserveOnly, Resolve(new SafetyInputs { EnvironmentCeilingRaw = "Full" }));

    [Theory]
    [InlineData("2")]
    [InlineData("Off, Full")]
    [InlineData("enforce")]
    [InlineData("full!")]
    public void Resolve_EnvironmentInvalid_IsOffWithDetail(string raw)
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, EnvironmentCeilingRaw = raw });

        Assert.Equal(SafetyCeiling.Off, resolution.Ceiling);
        Assert.Contains("无效", resolution.Sources.Single(s => s.Name == SafetySourceNames.EnvironmentVariable).Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Resolve_EnvironmentEmpty_TreatedAsUnset(string? raw)
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, EnvironmentCeilingRaw = raw });

        Assert.Equal(SafetyCeiling.Full, resolution.Ceiling);
        Assert.Null(SourceCeiling(resolution, SafetySourceNames.EnvironmentVariable));
    }

    [Theory]
    [InlineData("personal")]
    [InlineData("vm")]
    [InlineData("companyx")]
    public void Resolve_HostProfileOtherThanCompany_HasNoEffect(string raw) =>
        Assert.Equal(SafetyCeiling.Full, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, HostProfileRaw = raw }));

    [Fact]
    public void Resolve_PanicFlag_IsOff() =>
        Assert.Equal(SafetyCeiling.Off, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, PanicFlagPresent = true }));

    [Fact]
    public void Resolve_RuntimePanic_IsOff() =>
        Assert.Equal(SafetyCeiling.Off, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, RuntimePanicActive = true }));

    [Fact]
    public void Resolve_UntrustedDataRoot_IsOff() =>
        Assert.Equal(SafetyCeiling.Off, Resolve(new SafetyInputs { TrustedFileCeiling = SafetyCeiling.Full, DataRootUntrusted = true }));

    [Fact]
    public void Resolve_UntrustedFileReportedAsDetailOnly_IsObserveOnly()
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs { TrustedFileDetail = "不受信任：Users 有写权限" });

        Assert.Equal(SafetyCeiling.ObserveOnly, resolution.Ceiling);
        Assert.Equal("不受信任：Users 有写权限", resolution.Sources.Single(s => s.Name == SafetySourceNames.TrustedFile).Detail);
    }

    [Fact]
    public void Resolve_Always_ListsAllSevenSourcesInOrder()
    {
        var resolution = SafetyCeilingResolver.Resolve(new SafetyInputs
        {
            TrustedFileCeiling = SafetyCeiling.Full,
            EnvironmentCeilingRaw = "Off",
            HostProfileRaw = "company",
            PanicFlagPresent = true,
            RuntimePanicActive = true,
            DataRootUntrusted = true,
        });

        Assert.Equal(AllSourceNames, resolution.Sources.Select(s => s.Name));
    }

    [Fact]
    public void Compute_UnknownSourceWithFull_CannotRaiseCeiling()
    {
        var sources = new[]
        {
            new CeilingSourceResult(SafetySourceNames.Baseline, SafetyCeiling.ObserveOnly, ""),
            new CeilingSourceResult("SomethingElse", SafetyCeiling.Full, ""),
        };

        Assert.Equal(SafetyCeiling.ObserveOnly, SafetyCeilingResolver.Compute(sources));
    }
}
