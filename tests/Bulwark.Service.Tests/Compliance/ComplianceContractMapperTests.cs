using Bulwark.Contracts;
using Bulwark.Core.Compliance;
using Bulwark.Service.Compliance;

namespace Bulwark.Service.Tests.Compliance;

public sealed class ComplianceContractMapperTests
{
    [Fact]
    public void ToContract_UnknownValues_AreConservative()
    {
        Assert.Equal(ComplianceStatusValue.Unknown, ComplianceContractMapper.ToContract((ComplianceStatus)99));
        Assert.Equal(ComplianceSeverityValue.High, ComplianceContractMapper.ToContract((ComplianceSeverity)99));
        Assert.Equal(ComplianceCategoryValue.Hardening, ComplianceContractMapper.ToContract((ComplianceCategory)99));
        Assert.Equal(ComplianceStatus.Unknown, ComplianceContractMapper.ToCore((ComplianceStatusValue)99));
    }

    [Fact]
    public void RoundTrip_ReportThroughContract_RestoresKnownChecksOnly()
    {
        var check = new StubCheck("test.check", "测试项") { Status = ComplianceStatus.Warning };
        var report = new ComplianceReport
        {
            CollectedAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
            Overall = ComplianceStatus.Warning,
            Checks = [new ComplianceCheckReport(check, check.Evaluate(FakeFactSource.Unavailable(DateTimeOffset.UnixEpoch)))],
        };
        var info = ComplianceContractMapper.ToContract(report) with { };
        var withRemoved = info with
        {
            Checks = [.. info.Checks, info.Checks[0] with { Id = "removed.check" }],
        };

        var restored = ComplianceContractMapper.ToCore(withRemoved, [check]);

        Assert.Equal(report.CollectedAt, restored.CollectedAt);
        Assert.Equal(ComplianceStatus.Warning, restored.Overall);
        var item = Assert.Single(restored.Checks);
        Assert.Same(check, item.Check);
        Assert.Equal(ComplianceStatus.Warning, item.Result.Status);
        Assert.Equal("建议", item.Result.Recommendation);
    }
}
