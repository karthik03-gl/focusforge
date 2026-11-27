using System.Text.Json;

namespace FocusForge.Contracts;

public enum RuleAction
{
    Allow = 0,
    Block = 1
}

public enum WebsiteRuleKind
{
    Domain = 0,
    UrlPrefix = 1,
    Wildcard = 2
}

public enum YouTubeStudyPolicy
{
    Off = 0,
    Strict = 1,
    Guided = 2
}

public sealed record ApplicationRuleContract(
    Guid Id,
    string ExecutablePath,
    RuleAction Action,
    bool Enabled);

public sealed record WebsiteRuleContract(
    Guid Id,
    WebsiteRuleKind Kind,
    string Value,
    RuleAction Action,
    bool Enabled,
    string? Category);

public sealed record YouTubePolicyContract(
    YouTubeStudyPolicy Policy,
    int ViewingLimitMinutes,
    bool HideHome,
    bool HideRecommendations,
    bool HideComments,
    bool DisableAutoplay,
    IReadOnlyList<string> AllowedVideoIds,
    IReadOnlyList<string> AllowedChannelIds,
    IReadOnlyList<string> AllowedPlaylistIds);

public sealed record PolicySnapshot(
    long Revision,
    bool SessionActive,
    IReadOnlyList<ApplicationRuleContract> ApplicationRules,
    IReadOnlyList<WebsiteRuleContract>? WebsiteRules = null,
    YouTubePolicyContract? YouTube = null);

public sealed record ExtensionPolicySnapshot(
    long Revision,
    bool SessionActive,
    IReadOnlyList<WebsiteRuleContract> WebsiteRules,
    YouTubePolicyContract YouTube,
    string? ActiveSessionName = null,
    DateTimeOffset? ActiveSessionEndsAtUtc = null);

public sealed record PolicyDecision(
    RuleAction Action,
    string Reason,
    Guid? RuleId = null);

public sealed record ServiceHealthContract(
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset LastPolicyRefreshUtc,
    DateTimeOffset LastProcessScanUtc,
    long PolicyRevision,
    int BlockedAttemptsSinceStart,
    string? LastError);

public sealed record PipeRequest(int Version, string Operation, JsonElement? Payload = null);

public sealed record PipeResponse<T>(
    int Version,
    bool Success,
    T? Data,
    string? Error = null);
