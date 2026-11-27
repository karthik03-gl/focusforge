using FocusForge.Contracts;
using FocusForge.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace FocusForge.Service.Policy;

public sealed class PolicyStore(IDbContextFactory<FocusForgeDbContext> contextFactory)
{
    public async Task<PolicySnapshot> LoadAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rules = await context.ApplicationRules.AsNoTracking()
            .Where(rule => rule.Enabled)
            .Select(rule => new ApplicationRuleContract(
                rule.Id,
                rule.ExecutablePath,
                rule.Action,
                rule.Enabled))
            .ToListAsync(cancellationToken);
        var websiteRules = await context.WebsiteRules.AsNoTracking()
            .Where(rule => rule.Enabled)
            .Select(rule => new WebsiteRuleContract(
                rule.Id,
                rule.Kind,
                rule.Value,
                rule.Action,
                rule.Enabled,
                rule.Category))
            .ToListAsync(cancellationToken);
        var settings = await context.ApplicationSettings.AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        var allowances = await context.YouTubeAllowances.AsNoTracking()
            .ToListAsync(cancellationToken);
        var nowTicks = now.UtcTicks;
        var activeSession = await context.FocusSessions.AsNoTracking()
            .Where(session => session.StartsAtUtcTicks <= nowTicks && session.EndsAtUtcTicks > nowTicks)
            .OrderBy(session => session.EndsAtUtcTicks)
            .FirstOrDefaultAsync(cancellationToken);

        var latestRuleUpdate = await context.ApplicationRules.AsNoTracking()
            .Select(rule => (long?)rule.UpdatedAtUtcTicks)
            .MaxAsync(cancellationToken) ?? 0;
        var latestWebsiteUpdate = await context.WebsiteRules.AsNoTracking()
            .Select(rule => (long?)rule.UpdatedAtUtcTicks)
            .MaxAsync(cancellationToken) ?? 0;
        var latestSettingUpdate = await context.ApplicationSettings.AsNoTracking()
            .Select(setting => (long?)setting.UpdatedAtUtcTicks)
            .MaxAsync(cancellationToken) ?? 0;
        var latestAllowanceUpdate = await context.YouTubeAllowances.AsNoTracking()
            .Select(item => (long?)item.UpdatedAtUtcTicks)
            .MaxAsync(cancellationToken) ?? 0;
        var revision = new[]
        {
            latestRuleUpdate,
            latestWebsiteUpdate,
            latestSettingUpdate,
            latestAllowanceUpdate,
            activeSession?.UpdatedAtUtcTicks ?? 0
        }.Max();
        var alwaysOn = SettingFlag(settings, "protection.alwaysOn", false);
        return new(
            revision,
            alwaysOn || activeSession is not null && IsBlockingPhase(activeSession, nowTicks),
            rules,
            websiteRules,
            BuildYouTubePolicy(settings, allowances));
    }

    public async Task RecordBlockedAttemptAsync(
        string target,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.BlockedAttempts.Add(new BlockedAttemptEntity
        {
            OccurredAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks,
            Kind = "application",
            Target = target,
            RuleId = ruleId
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<object> GetDetailsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var nowTicks = now.UtcTicks;
        var ruleEntities = await context.ApplicationRules.AsNoTracking()
            .OrderBy(rule => rule.ExecutablePath)
            .ToListAsync(cancellationToken);
        var rules = ruleEntities.Select(rule => new
        {
            rule.Id,
            rule.ExecutablePath,
            Action = rule.Action.ToString().ToLowerInvariant(),
            rule.Enabled
        }).ToArray();
        var sessionEntity = await context.FocusSessions.AsNoTracking()
            .Where(item => item.StartsAtUtcTicks <= nowTicks && item.EndsAtUtcTicks > nowTicks)
            .OrderBy(item => item.EndsAtUtcTicks)
            .FirstOrDefaultAsync(cancellationToken);
        var session = sessionEntity is null ? null : new
        {
            sessionEntity.Id,
            sessionEntity.Name,
            StartsAtUtc = new DateTimeOffset(sessionEntity.StartsAtUtcTicks, TimeSpan.Zero),
            EndsAtUtc = new DateTimeOffset(sessionEntity.EndsAtUtcTicks, TimeSpan.Zero),
            sessionEntity.Locked,
            sessionEntity.Preset,
            sessionEntity.Goal,
            sessionEntity.Notes,
            sessionEntity.FocusMinutes,
            sessionEntity.BreakMinutes,
            BreakActive = !IsBlockingPhase(sessionEntity, nowTicks)
        };
        var websiteRuleEntities = await context.WebsiteRules.AsNoTracking()
            .OrderBy(rule => rule.Value)
            .ToListAsync(cancellationToken);
        var websiteRules = websiteRuleEntities.Select(rule => new
        {
            rule.Id,
            Kind = rule.Kind.ToString().ToLowerInvariant(),
            rule.Value,
            Action = rule.Action.ToString().ToLowerInvariant(),
            rule.Enabled,
            rule.Category
        }).ToArray();
        var settings = await context.ApplicationSettings.AsNoTracking()
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        var allowances = await context.YouTubeAllowances.AsNoTracking().ToListAsync(cancellationToken);
        var schedules = await context.ScheduledSessions.AsNoTracking()
            .OrderBy(item => item.StartMinuteOfDay)
            .Select(item => new
            {
                item.Id, item.Name, item.Enabled, item.TimeZoneId, item.DaysOfWeekMask,
                item.StartMinuteOfDay, item.DurationMinutes, item.Locked
            })
            .ToListAsync(cancellationToken);
        var historyEntities = await context.FocusSessions.AsNoTracking()
            .Where(item => item.EndsAtUtcTicks <= nowTicks)
            .OrderByDescending(item => item.EndsAtUtcTicks)
            .Take(20)
            .ToListAsync(cancellationToken);
        var history = historyEntities.Select(item => new
        {
            item.Id, item.Name, item.Preset, item.Goal, item.Notes,
            StartsAtUtc = new DateTimeOffset(item.StartsAtUtcTicks, TimeSpan.Zero),
            EndsAtUtc = new DateTimeOffset(item.EndsAtUtcTicks, TimeSpan.Zero),
            DurationMinutes = (int)Math.Round(TimeSpan.FromTicks(item.EndsAtUtcTicks - item.StartsAtUtcTicks).TotalMinutes)
        }).ToArray();
        var sevenDaysAgo = now.AddDays(-7).UtcTicks;
        var processUsageSeconds = await context.ProcessUsage.AsNoTracking()
            .Where(item => item.BucketStartUtcTicks >= sevenDaysAgo)
            .SumAsync(item => (int?)item.ActiveSeconds, cancellationToken) ?? 0;
        var websiteUsageSeconds = await context.WebsiteUsage.AsNoTracking()
            .Where(item => item.BucketStartUtcTicks >= sevenDaysAgo)
            .SumAsync(item => (int?)item.ActiveSeconds, cancellationToken) ?? 0;
        var topApplications = await context.ProcessUsage.AsNoTracking()
            .Where(item => item.BucketStartUtcTicks >= sevenDaysAgo)
            .GroupBy(item => item.ExecutablePath)
            .Select(group => new { Target = group.Key, ActiveSeconds = group.Sum(item => item.ActiveSeconds) })
            .OrderByDescending(item => item.ActiveSeconds)
            .Take(5)
            .ToListAsync(cancellationToken);
        var topWebsites = await context.WebsiteUsage.AsNoTracking()
            .Where(item => item.BucketStartUtcTicks >= sevenDaysAgo)
            .GroupBy(item => item.Domain)
            .Select(group => new { Target = group.Key, ActiveSeconds = group.Sum(item => item.ActiveSeconds) })
            .OrderByDescending(item => item.ActiveSeconds)
            .Take(5)
            .ToListAsync(cancellationToken);
        var analytics = new
        {
            BlockedLast7Days = await context.BlockedAttempts.AsNoTracking()
                .CountAsync(item => item.OccurredAtUtcTicks >= sevenDaysAgo, cancellationToken),
            ApplicationBlocks = await context.BlockedAttempts.AsNoTracking()
                .CountAsync(item => item.OccurredAtUtcTicks >= sevenDaysAgo && item.Kind == "application", cancellationToken),
            WebsiteBlocks = await context.BlockedAttempts.AsNoTracking()
                .CountAsync(item => item.OccurredAtUtcTicks >= sevenDaysAgo && item.Kind == "website", cancellationToken),
            ProcessUsageSeconds = processUsageSeconds,
            WebsiteUsageSeconds = websiteUsageSeconds,
            TopApplications = topApplications,
            TopWebsites = topWebsites
        };
        var extensionLastSeen = settings.TryGetValue("extension.lastSeenUtcTicks", out var lastSeenValue)
            && long.TryParse(lastSeenValue, out var lastSeenTicks)
                ? new DateTimeOffset(lastSeenTicks, TimeSpan.Zero)
                : (DateTimeOffset?)null;
        DateTimeOffset? ManagedDate(string key) => settings.TryGetValue(key, out var value)
            && long.TryParse(value, out var ticks) ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;
        return new
        {
            Rules = rules,
            WebsiteRules = websiteRules,
            YouTube = BuildYouTubePolicy(settings, allowances),
            Schedules = schedules,
            History = history,
            Analytics = analytics,
            Extension = new
            {
                Connected = extensionLastSeen.HasValue && now - extensionLastSeen.Value < TimeSpan.FromMinutes(2),
                LastSeenUtc = extensionLastSeen
            },
            ManagedAdultFilter = new
            {
                Enabled = SettingFlag(settings, "category.adult.enabled", false),
                LastSuccessUtc = ManagedDate("managed.adult.lastSuccessUtcTicks"),
                Count = settings.TryGetValue("managed.adult.count", out var managedCount)
                    && int.TryParse(managedCount, out var count) ? count : 0,
                Source = settings.GetValueOrDefault("managed.adult.source"),
                LastError = settings.GetValueOrDefault("managed.adult.lastError")
            },
            AlwaysOn = SettingFlag(settings, "protection.alwaysOn", false),
            ActiveSession = session
        };
    }

    public async Task RecordExtensionHeartbeatAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        await SetSettingAsync(context, "extension.lastSeenUtcTicks", now.ToString(), now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<(string? Name, DateTimeOffset? EndsAtUtc)> GetExtensionSessionAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var session = await context.FocusSessions.AsNoTracking()
            .Where(item => item.StartsAtUtcTicks <= now.UtcTicks && item.EndsAtUtcTicks > now.UtcTicks)
            .OrderBy(item => item.EndsAtUtcTicks)
            .FirstOrDefaultAsync(cancellationToken);
        if (session is not null)
            return (session.Name, new DateTimeOffset(session.EndsAtUtcTicks, TimeSpan.Zero));
        var alwaysOn = await context.ApplicationSettings.AsNoTracking()
            .Where(item => item.Key == "protection.alwaysOn")
            .Select(item => item.Value)
            .FirstOrDefaultAsync(cancellationToken);
        return (bool.TryParse(alwaysOn, out var enabled) && enabled ? "24/7 Protection" : null, null);
    }

    public async Task RecordProcessUsageAsync(
        string executablePath,
        int activeSeconds,
        CancellationToken cancellationToken)
    {
        var bucket = HourBucket(DateTimeOffset.UtcNow);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var usage = await context.ProcessUsage.FirstOrDefaultAsync(
            item => item.BucketStartUtcTicks == bucket && item.ExecutablePath == executablePath,
            cancellationToken);
        if (usage is null)
        {
            context.ProcessUsage.Add(new ProcessUsageEntity
            {
                BucketStartUtcTicks = bucket, ExecutablePath = executablePath,
                ActiveSeconds = activeSeconds, Category = "Uncategorized"
            });
        }
        else usage.ActiveSeconds += activeSeconds;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordWebsiteUsageAsync(
        string domain,
        int activeSeconds,
        CancellationToken cancellationToken)
    {
        var bucket = HourBucket(DateTimeOffset.UtcNow);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var usage = await context.WebsiteUsage.FirstOrDefaultAsync(
            item => item.BucketStartUtcTicks == bucket && item.Domain == domain,
            cancellationToken);
        if (usage is null)
        {
            context.WebsiteUsage.Add(new WebsiteUsageEntity
            {
                BucketStartUtcTicks = bucket, Domain = domain,
                ActiveSeconds = activeSeconds, Category = "Uncategorized"
            });
        }
        else usage.ActiveSeconds += activeSeconds;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> UpsertApplicationRuleAsync(
        string executablePath,
        RuleAction action,
        CancellationToken cancellationToken)
    {
        var normalizedPath = Path.GetFullPath(executablePath.Trim());
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var existing = await context.ApplicationRules
            .FirstOrDefaultAsync(
                rule => rule.ExecutablePath.ToUpper() == normalizedPath.ToUpper(),
                cancellationToken);
        if (existing is null)
        {
            existing = new ApplicationRuleEntity
            {
                Id = Guid.NewGuid(),
                ExecutablePath = normalizedPath,
                Action = action,
                Enabled = true,
                UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks
            };
            context.ApplicationRules.Add(existing);
        }
        else
        {
            existing.Action = action;
            existing.Enabled = true;
            existing.UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        }

        await context.SaveChangesAsync(cancellationToken);
        return existing.Id;
    }

    public async Task RemoveApplicationRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var rule = await context.ApplicationRules.FindAsync([ruleId], cancellationToken);
        if (rule is null) return;
        context.ApplicationRules.Remove(rule);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> StartSessionAsync(
        string name,
        int durationMinutes,
        bool locked,
        string? preset,
        string? goal,
        int focusMinutes,
        int breakMinutes,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existingSessions = await context.FocusSessions
            .Where(session => session.EndsAtUtcTicks > now.UtcTicks)
            .ToListAsync(cancellationToken);
        foreach (var existing in existingSessions.Where(session => !session.Locked))
        {
            existing.EndsAtUtcTicks = now.UtcTicks;
            existing.UpdatedAtUtcTicks = now.UtcTicks;
        }

        if (existingSessions.Any(session => session.Locked))
        {
            throw new InvalidOperationException("A locked focus session is already active.");
        }

        var session = new FocusSessionEntity
        {
            Id = Guid.NewGuid(),
            Name = name,
            StartsAtUtcTicks = now.UtcTicks,
            EndsAtUtcTicks = now.AddMinutes(durationMinutes).UtcTicks,
            Locked = locked,
            Preset = preset,
            Goal = goal,
            FocusMinutes = focusMinutes,
            BreakMinutes = breakMinutes,
            UpdatedAtUtcTicks = now.UtcTicks
        };
        context.FocusSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);
        return session.Id;
    }

    public async Task<Guid> UpsertScheduleAsync(
        Guid? scheduleId,
        string name,
        string timeZoneId,
        int daysOfWeekMask,
        int startMinuteOfDay,
        int durationMinutes,
        bool locked,
        CancellationToken cancellationToken)
    {
        _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var schedule = scheduleId.HasValue
            ? await context.ScheduledSessions.FindAsync([scheduleId.Value], cancellationToken)
            : null;
        if (schedule is null)
        {
            schedule = new ScheduledSessionEntity
            {
                Id = Guid.NewGuid(), Name = name, TimeZoneId = timeZoneId,
                DaysOfWeekMask = daysOfWeekMask, StartMinuteOfDay = startMinuteOfDay,
                DurationMinutes = durationMinutes, Locked = locked, Enabled = true,
                UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks
            };
            context.ScheduledSessions.Add(schedule);
        }
        else
        {
            schedule.Name = name;
            schedule.TimeZoneId = timeZoneId;
            schedule.DaysOfWeekMask = daysOfWeekMask;
            schedule.StartMinuteOfDay = startMinuteOfDay;
            schedule.DurationMinutes = durationMinutes;
            schedule.Locked = locked;
            schedule.Enabled = true;
            schedule.UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        }
        await context.SaveChangesAsync(cancellationToken);
        return schedule.Id;
    }

    public async Task RemoveScheduleAsync(Guid scheduleId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var schedule = await context.ScheduledSessions.FindAsync([scheduleId], cancellationToken);
        if (schedule is null) return;
        context.ScheduledSessions.Remove(schedule);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task StopActiveSessionAsync(CancellationToken cancellationToken)
    {
        var nowTicks = DateTimeOffset.UtcNow.UtcTicks;
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sessions = await context.FocusSessions
            .Where(session => session.StartsAtUtcTicks <= nowTicks && session.EndsAtUtcTicks > nowTicks)
            .ToListAsync(cancellationToken);
        if (sessions.Any(session => session.Locked))
        {
            throw new InvalidOperationException("Locked sessions cannot be stopped early.");
        }

        foreach (var session in sessions)
        {
            session.EndsAtUtcTicks = nowTicks;
            session.UpdatedAtUtcTicks = nowTicks;
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<object> GetRecentBlockedAttemptsAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var attemptEntities = await context.BlockedAttempts.AsNoTracking()
            .OrderByDescending(attempt => attempt.OccurredAtUtcTicks)
            .Take(25)
            .ToListAsync(cancellationToken);
        var attempts = attemptEntities.Select(attempt => new
        {
            attempt.Id,
            OccurredAtUtc = new DateTimeOffset(attempt.OccurredAtUtcTicks, TimeSpan.Zero),
            attempt.Kind,
            attempt.Target,
            attempt.RuleId
        }).ToArray();
        return attempts;
    }

    public async Task<Guid> UpsertWebsiteRuleAsync(
        WebsiteRuleKind kind,
        string value,
        RuleAction action,
        string? category,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var existing = await context.WebsiteRules.FirstOrDefaultAsync(
            rule => rule.Kind == kind && rule.Value == value,
            cancellationToken);
        if (existing is null)
        {
            existing = new WebsiteRuleEntity
            {
                Id = Guid.NewGuid(),
                Kind = kind,
                Value = value,
                Action = action,
                Enabled = true,
                Category = category,
                UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks
            };
            context.WebsiteRules.Add(existing);
        }
        else
        {
            existing.Action = action;
            existing.Enabled = true;
            existing.Category = category;
            existing.UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        }
        await context.SaveChangesAsync(cancellationToken);
        return existing.Id;
    }

    public async Task RemoveWebsiteRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var rule = await context.WebsiteRules.FindAsync([ruleId], cancellationToken);
        if (rule is null) return;
        context.WebsiteRules.Remove(rule);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SetBuiltInCategoryAsync(
        string category,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var domains = CategoryCatalog.GetDomains(category);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var label = $"Built-in:{category.ToLowerInvariant()}";
        var existing = await context.WebsiteRules
            .Where(rule => rule.Category == label)
            .ToListAsync(cancellationToken);
        var managedLabel = $"Managed:{category.ToLowerInvariant()}";
        if (!enabled)
        {
            context.WebsiteRules.RemoveRange(existing);
            var managed = await context.WebsiteRules
                .Where(rule => rule.Category == managedLabel)
                .ToListAsync(cancellationToken);
            context.WebsiteRules.RemoveRange(managed);
        }
        else
        {
            var existingDomains = existing.Select(rule => rule.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var domain in domains.Where(domain => !existingDomains.Contains(domain)))
            {
                context.WebsiteRules.Add(new WebsiteRuleEntity
                {
                    Id = Guid.NewGuid(), Kind = WebsiteRuleKind.Domain, Value = domain,
                    Action = RuleAction.Block, Enabled = true, Category = label,
                    UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks
                });
            }
        }
        var now = DateTimeOffset.UtcNow.UtcTicks;
        await SetSettingAsync(context, $"category.{category.ToLowerInvariant()}.enabled", enabled.ToString(), now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> ImportBlocklistAsync(
        string name,
        string content,
        RuleAction action,
        CancellationToken cancellationToken)
    {
        var domains = BlocklistParser.ParseDomains(content, 500);
        if (domains.Count == 0) throw new InvalidOperationException("The blocklist contained no valid domains.");
        var safeName = new string(name.Where(character => char.IsLetterOrDigit(character) || character is '-' or '_').ToArray());
        if (safeName.Length == 0) throw new InvalidOperationException("The blocklist name is invalid.");
        var category = $"Imported:{safeName[..Math.Min(safeName.Length, 40)]}";
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var oldRules = await context.WebsiteRules.Where(rule => rule.Category == category).ToListAsync(cancellationToken);
        context.WebsiteRules.RemoveRange(oldRules);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        context.WebsiteRules.AddRange(domains.Select(domain => new WebsiteRuleEntity
        {
            Id = Guid.NewGuid(), Kind = WebsiteRuleKind.Domain, Value = domain,
            Action = action, Enabled = true, Category = category, UpdatedAtUtcTicks = now
        }));
        await SetSettingAsync(context, $"blocklist.{safeName}.lastUpdatedUtcTicks", now.ToString(), now, cancellationToken);
        await SetSettingAsync(context, $"blocklist.{safeName}.count", domains.Count.ToString(), now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return domains.Count;
    }

    public async Task ReplaceManagedCategoryAsync(
        string categoryName,
        IReadOnlyCollection<string> domains,
        string source,
        CancellationToken cancellationToken)
    {
        var category = $"Managed:{categoryName}";
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var oldRules = await context.WebsiteRules.Where(rule => rule.Category == category).ToListAsync(cancellationToken);
        context.WebsiteRules.RemoveRange(oldRules);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        context.WebsiteRules.AddRange(domains.Select(domain => new WebsiteRuleEntity
        {
            Id = Guid.NewGuid(), Kind = WebsiteRuleKind.Domain, Value = domain,
            Action = RuleAction.Block, Enabled = true, Category = category, UpdatedAtUtcTicks = now
        }));
        await SetSettingAsync(context, $"managed.{categoryName}.lastSuccessUtcTicks", now.ToString(), now, cancellationToken);
        await SetSettingAsync(context, $"managed.{categoryName}.source", source, now, cancellationToken);
        await SetSettingAsync(context, $"managed.{categoryName}.count", domains.Count.ToString(), now, cancellationToken);
        await SetSettingAsync(context, $"managed.{categoryName}.lastError", string.Empty, now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RecordManagedUpdateFailureAsync(
        string categoryName,
        string error,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        await SetSettingAsync(context, $"managed.{categoryName}.lastError", error[..Math.Min(error.Length, 500)], now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SetYouTubePolicyAsync(
        YouTubeStudyPolicy studyPolicy,
        int viewingLimitMinutes,
        bool? hideHome,
        bool? hideRecommendations,
        bool? hideComments,
        bool? disableAutoplay,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        await SetSettingAsync(context, "youtube.policy", studyPolicy.ToString().ToLowerInvariant(), now, cancellationToken);
        await SetSettingAsync(context, "youtube.limitMinutes", viewingLimitMinutes.ToString(), now, cancellationToken);
        if (hideHome.HasValue)
            await SetSettingAsync(context, "youtube.hideHome", hideHome.Value.ToString(), now, cancellationToken);
        if (hideRecommendations.HasValue)
            await SetSettingAsync(context, "youtube.hideRecommendations", hideRecommendations.Value.ToString(), now, cancellationToken);
        if (hideComments.HasValue)
            await SetSettingAsync(context, "youtube.hideComments", hideComments.Value.ToString(), now, cancellationToken);
        if (disableAutoplay.HasValue)
            await SetSettingAsync(context, "youtube.disableAutoplay", disableAutoplay.Value.ToString(), now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SetAlwaysOnAsync(bool enabled, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        await SetSettingAsync(
            context, "protection.alwaysOn", enabled.ToString(),
            DateTimeOffset.UtcNow.UtcTicks, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Guid> AddYouTubeAllowanceAsync(
        string kind,
        string contentId,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var existing = await context.YouTubeAllowances.FirstOrDefaultAsync(
            item => item.Kind == kind && item.ContentId == contentId,
            cancellationToken);
        if (existing is not null) return existing.Id;
        var allowance = new YouTubeAllowanceEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ContentId = contentId,
            UpdatedAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks
        };
        context.YouTubeAllowances.Add(allowance);
        await context.SaveChangesAsync(cancellationToken);
        return allowance.Id;
    }

    public async Task RemoveYouTubeAllowanceAsync(
        string kind,
        string contentId,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePolicyMutableAsync(context, cancellationToken);
        var allowance = await context.YouTubeAllowances.FirstOrDefaultAsync(
            item => item.Kind == kind && item.ContentId == contentId,
            cancellationToken);
        if (allowance is null) return;
        context.YouTubeAllowances.Remove(allowance);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordWebsiteAttemptAsync(
        string domain,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.BlockedAttempts.Add(new BlockedAttemptEntity
        {
            OccurredAtUtcTicks = DateTimeOffset.UtcNow.UtcTicks,
            Kind = "website",
            Target = domain,
            RuleId = ruleId
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    private static async Task SetSettingAsync(
        FocusForgeDbContext context,
        string key,
        string value,
        long nowTicks,
        CancellationToken cancellationToken)
    {
        var setting = await context.ApplicationSettings.FindAsync([key], cancellationToken);
        if (setting is null)
        {
            context.ApplicationSettings.Add(new ApplicationSettingEntity
            {
                Key = key,
                Value = value,
                UpdatedAtUtcTicks = nowTicks
            });
        }
        else
        {
            setting.Value = value;
            setting.UpdatedAtUtcTicks = nowTicks;
        }
    }

    private static YouTubePolicyContract BuildYouTubePolicy(
        IReadOnlyDictionary<string, string> settings,
        IReadOnlyCollection<YouTubeAllowanceEntity> allowances)
    {
        var policy = settings.TryGetValue("youtube.policy", out var policyValue)
            && Enum.TryParse<YouTubeStudyPolicy>(policyValue, ignoreCase: true, out var parsed)
                ? parsed
                : YouTubeStudyPolicy.Off;
        var limit = settings.TryGetValue("youtube.limitMinutes", out var limitValue)
            && int.TryParse(limitValue, out var parsedLimit)
                ? Math.Clamp(parsedLimit, 5, 240)
                : 45;
        bool Flag(string key, bool defaultValue) =>
            settings.TryGetValue(key, out var value) && bool.TryParse(value, out var parsedFlag)
                ? parsedFlag
                : defaultValue;
        return new(
            policy,
            limit,
            Flag("youtube.hideHome", true),
            Flag("youtube.hideRecommendations", true),
            Flag("youtube.hideComments", true),
            Flag("youtube.disableAutoplay", true),
            allowances.Where(item => item.Kind == "video").Select(item => item.ContentId).ToArray(),
            allowances.Where(item => item.Kind == "channel").Select(item => item.ContentId).ToArray(),
            allowances.Where(item => item.Kind == "playlist").Select(item => item.ContentId).ToArray());
    }

    private static bool SettingFlag(
        IReadOnlyDictionary<string, string> settings,
        string key,
        bool defaultValue) =>
        settings.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed)
            ? parsed
            : defaultValue;

    private static bool IsBlockingPhase(FocusSessionEntity session, long nowTicks)
    {
        if (session.FocusMinutes <= 0 || session.BreakMinutes <= 0) return true;
        var elapsedMinutes = TimeSpan.FromTicks(Math.Max(0, nowTicks - session.StartsAtUtcTicks)).TotalMinutes;
        var cycle = session.FocusMinutes + session.BreakMinutes;
        return elapsedMinutes % cycle < session.FocusMinutes;
    }

    private static long HourBucket(DateTimeOffset value) =>
        new DateTimeOffset(value.Year, value.Month, value.Day, value.Hour, 0, 0, TimeSpan.Zero).UtcTicks;

    private static async Task EnsurePolicyMutableAsync(
        FocusForgeDbContext context,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow.UtcTicks;
        if (await context.FocusSessions.AnyAsync(
                session => session.Locked
                    && session.StartsAtUtcTicks <= now
                    && session.EndsAtUtcTicks > now,
                cancellationToken))
            throw new InvalidOperationException("Policy changes are disabled while Locked Mode is active.");
    }
}
