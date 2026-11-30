using System.Text.RegularExpressions;

using Bulwark.Core.Compliance.Checks;

namespace Bulwark.Core.Tests.Compliance;

public sealed partial class ComplianceChecksTests
{
    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9_-]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [Fact]
    public void All_Always_ContainsExactlyTwentyChecksWithUniqueValidIds()
    {
        var ids = ComplianceChecks.All.Select(c => c.Id).ToList();

        Assert.Equal(20, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ids, id => Assert.Matches(IdPattern(), id));
    }

    [Fact]
    public void All_Always_MatchesAdrTable()
    {
        var actual = ComplianceChecks.All
            .Select(c => (c.Id, c.Title, c.Category, c.Severity))
            .OrderBy(x => x.Id, StringComparer.Ordinal);
        var expected = ExpectedChecks.All
            .Select(e => (e.Id, e.Title, e.Category, e.Severity))
            .OrderBy(x => x.Id, StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void All_Always_ContainsOnlySealedTypes()
    {
        Assert.All(ComplianceChecks.All, c => Assert.True(c.GetType().IsSealed, c.GetType().Name));
    }
}
