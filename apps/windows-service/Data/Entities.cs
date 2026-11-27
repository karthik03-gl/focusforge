using FocusForge.Contracts;

namespace FocusForge.Service.Data;

public sealed class ApplicationRuleEntity
{
    public Guid Id { get; set; }
    public required string ExecutablePath { get; set; }
    public RuleAction Action { get; set; }
    public bool Enabled { get; set; } = true;
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class FocusSessionEntity
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public long StartsAtUtcTicks { get; set; }
    public long EndsAtUtcTicks { get; set; }
    public bool Locked { get; set; }
    public string? Preset { get; set; }
    public string? Goal { get; set; }
    public string? Notes { get; set; }
    public int FocusMinutes { get; set; }
    public int BreakMinutes { get; set; }
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class BlockedAttemptEntity
{
    public long Id { get; set; }
    public long OccurredAtUtcTicks { get; set; }
    public required string Kind { get; set; }
    public required string Target { get; set; }
    public Guid? RuleId { get; set; }
    public Guid? SessionId { get; set; }
}

public sealed class WebsiteRuleEntity
{
    public Guid Id { get; set; }
    public WebsiteRuleKind Kind { get; set; }
    public required string Value { get; set; }
    public RuleAction Action { get; set; }
    public bool Enabled { get; set; } = true;
    public string? Category { get; set; }
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class YouTubeAllowanceEntity
{
    public Guid Id { get; set; }
    public required string Kind { get; set; }
    public required string ContentId { get; set; }
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class ApplicationSettingEntity
{
    public required string Key { get; set; }
    public required string Value { get; set; }
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class ScheduledSessionEntity
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public bool Enabled { get; set; } = true;
    public required string TimeZoneId { get; set; }
    public int DaysOfWeekMask { get; set; }
    public int StartMinuteOfDay { get; set; }
    public int DurationMinutes { get; set; }
    public bool Locked { get; set; }
    public long? LastStartedAtUtcTicks { get; set; }
    public long UpdatedAtUtcTicks { get; set; }
}

public sealed class WebsiteUsageEntity
{
    public long Id { get; set; }
    public long BucketStartUtcTicks { get; set; }
    public required string Domain { get; set; }
    public int ActiveSeconds { get; set; }
    public required string Category { get; set; }
}

public sealed class ProcessUsageEntity
{
    public long Id { get; set; }
    public long BucketStartUtcTicks { get; set; }
    public required string ExecutablePath { get; set; }
    public int ActiveSeconds { get; set; }
    public required string Category { get; set; }
}
