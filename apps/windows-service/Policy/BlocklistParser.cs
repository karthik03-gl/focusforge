using System.Globalization;

namespace FocusForge.Service.Policy;

public static class BlocklistParser
{
    public static IReadOnlyList<string> ParseDomains(string content, int maximumDomains)
    {
        if (maximumDomains is < 1 or > 100_000) throw new ArgumentOutOfRangeException(nameof(maximumDomains));
        var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Split('#', 2)[0].Trim();
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var candidate = parts.Length > 1 && System.Net.IPAddress.TryParse(parts[0], out _)
                ? parts[1]
                : parts[0];
            candidate = candidate.Trim().TrimEnd('.').ToLowerInvariant();
            if (candidate is "localhost" or "localhost.localdomain" or "broadcasthost"
                or "ip6-localhost" or "ip6-loopback" or "ip6-allnodes" or "ip6-allrouters"
                || candidate.Contains('*')) continue;
            try { candidate = new IdnMapping().GetAscii(candidate); }
            catch (ArgumentException) { continue; }
            if (Uri.CheckHostName(candidate) != UriHostNameType.Dns) continue;
            domains.Add(candidate);
            if (domains.Count >= maximumDomains) break;
        }
        return domains.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
