using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using FocusForge.Contracts;

namespace FocusForge.Service.Enforcement;

public sealed class HostsFilePolicyWriter(string hostsFilePath, string backupFilePath)
{
    public const string BeginMarker = "# FocusForge managed entries - BEGIN";
    public const string EndMarker = "# FocusForge managed entries - END";

    public bool Apply(PolicySnapshot snapshot)
    {
        var domains = BuildBlockedDomains(snapshot);
        var existing = File.Exists(hostsFilePath)
            ? File.ReadAllText(hostsFilePath)
            : string.Empty;
        var unmanaged = RemoveManagedSection(existing).TrimEnd('\r', '\n');
        var managed = BuildManagedSection(domains);
        var desired = unmanaged.Length == 0
            ? managed
            : managed.Length == 0
                ? unmanaged + Environment.NewLine
                : unmanaged + Environment.NewLine + Environment.NewLine + managed;

        if (NormalizeNewLines(existing) == NormalizeNewLines(desired)) return false;

        var parent = Path.GetDirectoryName(hostsFilePath)
            ?? throw new InvalidOperationException("The hosts file has no parent directory.");
        Directory.CreateDirectory(parent);
        var backupParent = Path.GetDirectoryName(backupFilePath);
        if (!string.IsNullOrWhiteSpace(backupParent)) Directory.CreateDirectory(backupParent);
        if (File.Exists(hostsFilePath)
            && !existing.Contains(BeginMarker, StringComparison.Ordinal))
        {
            File.Copy(hostsFilePath, backupFilePath, overwrite: true);
        }

        try
        {
            using var stream = new FileStream(
                hostsFilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            stream.SetLength(0);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(desired);
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        catch
        {
            if (File.Exists(backupFilePath)) File.Copy(backupFilePath, hostsFilePath, overwrite: true);
            throw;
        }

        if (OperatingSystem.IsWindows()) _ = DnsFlushResolverCache();
        return true;
    }

    public static IReadOnlyList<string> BuildBlockedDomains(PolicySnapshot snapshot)
    {
        if (!snapshot.SessionActive || snapshot.WebsiteRules is null) return [];
        var browserOwnsYouTube = snapshot.YouTube?.Policy is YouTubeStudyPolicy.Strict or YouTubeStudyPolicy.Guided;

        var allowed = snapshot.WebsiteRules
            .Where(rule => rule.Enabled
                && rule.Kind == WebsiteRuleKind.Domain
                && rule.Action == RuleAction.Allow)
            .Select(rule => NormalizeDomain(rule.Value))
            .Where(domain => domain is not null)
            .Select(domain => domain!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return snapshot.WebsiteRules
            .Where(rule => rule.Enabled
                && rule.Kind == WebsiteRuleKind.Domain
                && rule.Action == RuleAction.Block)
            .Select(rule => NormalizeDomain(rule.Value))
            .Where(domain => domain is not null)
            .Select(domain => domain!)
            .Where(domain => !browserOwnsYouTube || !IsYouTubeDomain(domain))
            .SelectMany(WithCommonWwwAlias)
            .Where(domain => !allowed.Any(exception =>
                domain.Equals(exception, StringComparison.OrdinalIgnoreCase)
                || domain.EndsWith($".{exception}", StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Take(10_000)
            .ToArray();
    }

    private static bool IsYouTubeDomain(string domain) =>
        domain.Equals("youtube.com", StringComparison.OrdinalIgnoreCase)
        || domain.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase)
        || domain.Equals("youtu.be", StringComparison.OrdinalIgnoreCase)
        || domain.EndsWith(".youtu.be", StringComparison.OrdinalIgnoreCase);

    public static string RemoveManagedSection(string content)
    {
        var output = new List<string>();
        var insideManagedSection = false;
        foreach (var line in NormalizeNewLines(content).Split('\n'))
        {
            if (line.Trim().Equals(BeginMarker, StringComparison.Ordinal))
            {
                insideManagedSection = true;
                continue;
            }
            if (line.Trim().Equals(EndMarker, StringComparison.Ordinal))
            {
                insideManagedSection = false;
                continue;
            }
            if (!insideManagedSection) output.Add(line);
        }
        return string.Join(Environment.NewLine, output).TrimEnd('\r', '\n');
    }

    private static string BuildManagedSection(IReadOnlyList<string> domains)
    {
        if (domains.Count == 0) return string.Empty;
        var lines = new List<string>(domains.Count * 2 + 3)
        {
            BeginMarker,
            "# Generated by FocusForge. Manual changes inside this section are replaced."
        };
        foreach (var domain in domains)
        {
            lines.Add($"0.0.0.0 {domain}");
            lines.Add($":: {domain}");
        }
        lines.Add(EndMarker);
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static IEnumerable<string> WithCommonWwwAlias(string domain)
    {
        yield return domain;
        if (!domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) yield return $"www.{domain}";
    }

    private static string? NormalizeDomain(string value)
    {
        var candidate = value.Trim().TrimEnd('.').ToLowerInvariant();
        if (candidate.StartsWith("*.")) candidate = candidate[2..];
        if (candidate is "localhost" or "localhost.localdomain" or "broadcasthost"
            || candidate.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || IPAddress.TryParse(candidate, out _)) return null;
        try { candidate = new IdnMapping().GetAscii(candidate); }
        catch (ArgumentException) { return null; }
        return Uri.CheckHostName(candidate) == UriHostNameType.Dns ? candidate : null;
    }

    private static string NormalizeNewLines(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    [DllImport("dnsapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DnsFlushResolverCache();
}
