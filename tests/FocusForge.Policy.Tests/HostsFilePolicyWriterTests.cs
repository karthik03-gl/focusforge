using FocusForge.Contracts;
using FocusForge.Service.Enforcement;
using Xunit;

namespace FocusForge.Policy.Tests;

public sealed class HostsFilePolicyWriterTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"focusforge-hosts-{Guid.NewGuid():N}");

    [Fact]
    public void ActiveDomainRules_AreAddedWithoutChangingUnmanagedEntries()
    {
        Directory.CreateDirectory(_directory);
        var hostsPath = Path.Combine(_directory, "hosts");
        File.WriteAllText(hostsPath, "127.0.0.1 localhost\n10.0.0.4 internal.example\n");
        var writer = new HostsFilePolicyWriter(hostsPath, Path.Combine(_directory, "hosts.backup"));
        var snapshot = Snapshot(
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.com", RuleAction.Block, true, null));

        Assert.True(writer.Apply(snapshot));

        var content = File.ReadAllText(hostsPath);
        Assert.Contains("10.0.0.4 internal.example", content);
        Assert.Contains("0.0.0.0 example.com", content);
        Assert.Contains("0.0.0.0 www.example.com", content);
        Assert.Contains(HostsFilePolicyWriter.BeginMarker, content);
        Assert.True(File.Exists(Path.Combine(_directory, "hosts.backup")));
    }

    [Fact]
    public void ExplicitAllowRule_WinsOverGeneratedBlockAlias()
    {
        var rules = new WebsiteRuleContract[]
        {
            new(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.com", RuleAction.Block, true, null),
            new(Guid.NewGuid(), WebsiteRuleKind.Domain, "ads.example.com", RuleAction.Block, true, null),
            new(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.com", RuleAction.Allow, true, null)
        };

        var domains = HostsFilePolicyWriter.BuildBlockedDomains(Snapshot(rules));

        Assert.DoesNotContain("example.com", domains);
        Assert.DoesNotContain("www.example.com", domains);
        Assert.DoesNotContain("ads.example.com", domains);
    }

    [Fact]
    public void InactivePolicy_RemovesOnlyFocusForgeSection()
    {
        Directory.CreateDirectory(_directory);
        var hostsPath = Path.Combine(_directory, "hosts");
        File.WriteAllText(hostsPath,
            $"127.0.0.1 localhost\n{HostsFilePolicyWriter.BeginMarker}\n0.0.0.0 example.com\n{HostsFilePolicyWriter.EndMarker}\n10.0.0.4 internal.example\n");
        var writer = new HostsFilePolicyWriter(hostsPath, Path.Combine(_directory, "hosts.backup"));

        Assert.True(writer.Apply(new PolicySnapshot(2, false, [])));

        var content = File.ReadAllText(hostsPath);
        Assert.Contains("127.0.0.1 localhost", content);
        Assert.Contains("10.0.0.4 internal.example", content);
        Assert.DoesNotContain("example.com", content);
        Assert.DoesNotContain(HostsFilePolicyWriter.BeginMarker, content);
    }

    [Fact]
    public void PolicyRefresh_DoesNotOverwriteCleanRecoveryCopy()
    {
        Directory.CreateDirectory(_directory);
        var hostsPath = Path.Combine(_directory, "hosts");
        var backupPath = Path.Combine(_directory, "hosts.backup");
        const string original = "127.0.0.1 localhost\n10.0.0.4 internal.example\n";
        File.WriteAllText(hostsPath, original);
        var writer = new HostsFilePolicyWriter(hostsPath, backupPath);

        writer.Apply(Snapshot(
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.com", RuleAction.Block, true, null)));
        writer.Apply(Snapshot(
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.org", RuleAction.Block, true, null)));

        Assert.Equal(original, File.ReadAllText(backupPath));
    }

    [Fact]
    public void UrlAndWildcardRules_AreLeftForBrowserExtensions()
    {
        var domains = HostsFilePolicyWriter.BuildBlockedDomains(Snapshot(
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.UrlPrefix, "https://example.com/path", RuleAction.Block, true, null),
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Wildcard, "*://example.org/*", RuleAction.Block, true, null)));

        Assert.Empty(domains);
    }

    [Fact]
    public void StrictYouTubeMode_LeavesYouTubeForTheBrowserExtension()
    {
        var rules = new[]
        {
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Domain, "youtube.com", RuleAction.Block, true, null),
            new WebsiteRuleContract(Guid.NewGuid(), WebsiteRuleKind.Domain, "example.com", RuleAction.Block, true, null)
        };
        var youtube = new YouTubePolicyContract(
            YouTubeStudyPolicy.Strict, 45, true, true, true, true,
            ["dQw4w9WgXcQ"], [], []);

        var domains = HostsFilePolicyWriter.BuildBlockedDomains(new PolicySnapshot(1, true, [], rules, youtube));

        Assert.DoesNotContain("youtube.com", domains);
        Assert.DoesNotContain("www.youtube.com", domains);
        Assert.Contains("example.com", domains);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private static PolicySnapshot Snapshot(params WebsiteRuleContract[] rules) =>
        new(1, true, [], rules);
}
