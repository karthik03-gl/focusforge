using FocusForge.Contracts;

namespace FocusForge.Service.Policy;

public sealed class PolicyEngine
{
    public PolicyDecision DecideApplication(
        string executablePath,
        PolicySnapshot snapshot,
        bool isSystemProtected)
    {
        if (!snapshot.SessionActive)
        {
            return new(RuleAction.Allow, "No active focus session");
        }

        if (isSystemProtected)
        {
            return new(RuleAction.Allow, "Mandatory system safety exclusion");
        }

        var normalizedPath = NormalizePath(executablePath);
        var matches = snapshot.ApplicationRules
            .Where(rule => rule.Enabled && NormalizePath(rule.ExecutablePath) == normalizedPath)
            .ToArray();

        var exception = matches.FirstOrDefault(rule => rule.Action == RuleAction.Allow);
        if (exception is not null)
        {
            return new(RuleAction.Allow, "Explicit exception matched", exception.Id);
        }

        var blocked = matches.FirstOrDefault(rule => rule.Action == RuleAction.Block);
        return blocked is null
            ? new(RuleAction.Allow, "No active application rule matched")
            : new(RuleAction.Block, "Active application rule matched", blocked.Id);
    }

    internal static string NormalizePath(string path) =>
        Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar)
            .ToUpperInvariant();
}

