using FocusForge.Contracts;
using FocusForge.Service.Policy;
using Xunit;

namespace FocusForge.Policy.Tests;

public sealed class CatalogAndParserTests
{
    [Theory]
    [InlineData("adult")]
    [InlineData("social")]
    [InlineData("entertainment")]
    [InlineData("gambling")]
    [InlineData("games")]
    [InlineData("shopping")]
    [InlineData("news")]
    public void CategoryCatalog_ReturnsDomainsForAllBuiltInCategories(string category)
    {
        var domains = CategoryCatalog.GetDomains(category);

        Assert.NotEmpty(domains);
        Assert.All(domains, domain => Assert.Contains('.', domain));
    }

    [Fact]
    public void CategoryCatalog_ThrowsForUnknownCategory()
    {
        Assert.Throws<InvalidOperationException>(() => CategoryCatalog.GetDomains("unknown-category"));
    }

    [Fact]
    public void BlocklistParser_RespectsLimitAndDeduplicatesHosts()
    {
        var raw = """
            # comment line
            127.0.0.1 localhost
            0.0.0.0 alpha.example
            ::1 ip6-localhost
            ALPHA.EXAMPLE
            beta.example # inline comment
            gamma.example
            """;

        var domains = BlocklistParser.ParseDomains(raw, maximumDomains: 2);

        Assert.Equal(["alpha.example", "beta.example"], domains);
    }

    [Fact]
    public void PolicyEngine_InactiveSessionAllowsBlockedApplication()
    {
        var engine = new PolicyEngine();
        var snapshot = new PolicySnapshot(
            1,
            SessionActive: false,
            [new(Guid.NewGuid(), @"C:\Apps\Distraction.exe", RuleAction.Block, true)]);

        var decision = engine.DecideApplication(@"c:\apps\distraction.exe", snapshot, isSystemProtected: false);

        Assert.Equal(RuleAction.Allow, decision.Action);
    }
}
