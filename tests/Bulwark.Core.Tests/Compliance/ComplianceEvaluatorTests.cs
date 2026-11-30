using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Checks;

namespace Bulwark.Core.Tests.Compliance;

public sealed class ComplianceEvaluatorTests
{
    private static readonly ComplianceStatus Pass = ComplianceStatus.Pass;
    private static readonly ComplianceStatus Warning = ComplianceStatus.Warning;
    private static readonly ComplianceStatus Fail = ComplianceStatus.Fail;

    [Fact]
    public void Evaluate_CheckThrows_ThatCheckIsUnknownAndOthersStillRun()
    {
        IComplianceCheck[] checks =
        [
            new StubComplianceCheck("a.first", Pass),
            new StubComplianceCheck("a.broken", Pass, throws: true),
            new StubComplianceCheck("a.last", Fail, ComplianceSeverity.Low),
        ];

        var report = ComplianceEvaluator.Evaluate(checks, new FactsBuilder().Build());

        var broken = Assert.Single(report.Checks, r => r.Check.Id == "a.broken");
        Assert.Equal(ComplianceStatus.Unknown, broken.Result.Status);
        Assert.Equal("a.broken", broken.Result.CheckId);
        Assert.Equal("检查时发生错误", broken.Result.Detail);
        Assert.Equal(Pass, report.Checks.Single(r => r.Check.Id == "a.first").Result.Status);
        Assert.Equal(Fail, report.Checks.Single(r => r.Check.Id == "a.last").Result.Status);
        Assert.Equal(3, report.Checks.Count);
    }

    [Fact]
    public void Evaluate_AllPass_OverallPass()
    {
        var report = Evaluate(new StubComplianceCheck("a.one", Pass, ComplianceSeverity.High), new StubComplianceCheck("a.two", Pass));

        Assert.Equal(Pass, report.Overall);
    }

    [Fact]
    public void Evaluate_LowSeverityFail_OverallWarning()
    {
        var report = Evaluate(new StubComplianceCheck("a.one", Pass, ComplianceSeverity.High), new StubComplianceCheck("a.two", Fail, ComplianceSeverity.Low));

        Assert.Equal(Warning, report.Overall);
    }

    [Fact]
    public void Evaluate_HighSeverityWarning_OverallWarning()
    {
        var report = Evaluate(new StubComplianceCheck("a.one", Warning, ComplianceSeverity.High));

        Assert.Equal(Warning, report.Overall);
    }

    [Fact]
    public void Evaluate_HighSeverityFail_OverallFail()
    {
        var report = Evaluate(
            new StubComplianceCheck("a.one", Warning, ComplianceSeverity.Low),
            new StubComplianceCheck("a.two", Fail, ComplianceSeverity.High));

        Assert.Equal(Fail, report.Overall);
    }

    [Fact]
    public void Evaluate_OnlyUnknownAndNotApplicable_OverallPass()
    {
        var report = Evaluate(
            new StubComplianceCheck("a.one", ComplianceStatus.Unknown, ComplianceSeverity.High),
            new StubComplianceCheck("a.two", ComplianceStatus.NotApplicable, ComplianceSeverity.High),
            new StubComplianceCheck("a.three", Pass, throws: true));

        Assert.Equal(Pass, report.Overall);
    }

    [Fact]
    public void Evaluate_MixedChecks_SortedByCategoryThenSeverityDescThenId()
    {
        var report = Evaluate(
            new StubComplianceCheck("h.low", Pass, ComplianceSeverity.Low, ComplianceCategory.Hardening),
            new StubComplianceCheck("a.medium-b", Pass, ComplianceSeverity.Medium, ComplianceCategory.Antivirus),
            new StubComplianceCheck("f.high", Pass, ComplianceSeverity.High, ComplianceCategory.Firewall),
            new StubComplianceCheck("a.medium-a", Pass, ComplianceSeverity.Medium, ComplianceCategory.Antivirus),
            new StubComplianceCheck("h.high", Pass, ComplianceSeverity.High, ComplianceCategory.Hardening),
            new StubComplianceCheck("a.high", Pass, ComplianceSeverity.High, ComplianceCategory.Antivirus));

        Assert.Equal(
            ["a.high", "a.medium-a", "a.medium-b", "f.high", "h.high", "h.low"],
            report.Checks.Select(r => r.Check.Id));
    }

    [Fact]
    public void Evaluate_Always_CopiesCollectedAtFromFacts()
    {
        var collectedAt = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var report = ComplianceEvaluator.Evaluate([], new FactsBuilder().WithCollectedAt(collectedAt).Build());

        Assert.Equal(collectedAt, report.CollectedAt);
        Assert.Empty(report.Checks);
        Assert.Equal(Pass, report.Overall);
    }

    [Fact]
    public void Evaluate_AllChecksOnDefaultFacts_EveryCheckPasses()
    {
        var report = ComplianceEvaluator.Evaluate(ComplianceChecks.All, new FactsBuilder().Build());

        Assert.All(report.Checks, r => Assert.Equal(Pass, r.Result.Status));
        Assert.Equal(Pass, report.Overall);
        Assert.Equal(ComplianceChecks.All.Count, report.Checks.Count);
    }

    [Fact]
    public void Compare_StatusesChanged_ReturnsOnlyChangedItemsPresentBefore()
    {
        var before = Evaluate(
            new StubComplianceCheck("a.same", Pass),
            new StubComplianceCheck("a.fixed", Fail),
            new StubComplianceCheck("a.broke", Pass),
            new StubComplianceCheck("a.removed", Fail));
        var after = Evaluate(
            new StubComplianceCheck("a.same", Pass),
            new StubComplianceCheck("a.fixed", Pass),
            new StubComplianceCheck("a.broke", Warning),
            new StubComplianceCheck("a.added", Fail));

        var changes = ComplianceEvaluator.Compare(before, after);

        Assert.Equal(2, changes.Count);
        Assert.Contains(new ComplianceStatusChange("a.fixed", Fail, Pass), changes);
        Assert.Contains(new ComplianceStatusChange("a.broke", Pass, Warning), changes);
    }

    [Fact]
    public void Compare_SameReport_ReturnsEmpty()
    {
        var report = Evaluate(new StubComplianceCheck("a.one", Fail), new StubComplianceCheck("a.two", Pass));

        Assert.Empty(ComplianceEvaluator.Compare(report, report));
    }

    private static ComplianceReport Evaluate(params IComplianceCheck[] checks) =>
        ComplianceEvaluator.Evaluate(checks, new FactsBuilder().Build());
}
