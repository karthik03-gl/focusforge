using Microsoft.EntityFrameworkCore;

namespace FocusForge.Service.Data;

public sealed class FocusForgeDbContext(DbContextOptions<FocusForgeDbContext> options)
    : DbContext(options)
{
    public DbSet<ApplicationRuleEntity> ApplicationRules => Set<ApplicationRuleEntity>();
    public DbSet<FocusSessionEntity> FocusSessions => Set<FocusSessionEntity>();
    public DbSet<BlockedAttemptEntity> BlockedAttempts => Set<BlockedAttemptEntity>();
    public DbSet<WebsiteRuleEntity> WebsiteRules => Set<WebsiteRuleEntity>();
    public DbSet<YouTubeAllowanceEntity> YouTubeAllowances => Set<YouTubeAllowanceEntity>();
    public DbSet<ApplicationSettingEntity> ApplicationSettings => Set<ApplicationSettingEntity>();
    public DbSet<ScheduledSessionEntity> ScheduledSessions => Set<ScheduledSessionEntity>();
    public DbSet<WebsiteUsageEntity> WebsiteUsage => Set<WebsiteUsageEntity>();
    public DbSet<ProcessUsageEntity> ProcessUsage => Set<ProcessUsageEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApplicationRuleEntity>(entity =>
        {
            entity.HasKey(rule => rule.Id);
            entity.Property(rule => rule.ExecutablePath).HasMaxLength(1024).IsRequired();
            entity.HasIndex(rule => new { rule.Enabled, rule.ExecutablePath });
        });

        modelBuilder.Entity<FocusSessionEntity>(entity =>
        {
            entity.HasKey(session => session.Id);
            entity.Property(session => session.Name).HasMaxLength(120).IsRequired();
            entity.Property(session => session.Preset).HasMaxLength(64);
            entity.Property(session => session.Goal).HasMaxLength(500);
            entity.Property(session => session.Notes).HasMaxLength(2000);
            entity.HasIndex(session => new { session.StartsAtUtcTicks, session.EndsAtUtcTicks });
        });

        modelBuilder.Entity<BlockedAttemptEntity>(entity =>
        {
            entity.HasKey(attempt => attempt.Id);
            entity.Property(attempt => attempt.Kind).HasMaxLength(32).IsRequired();
            entity.Property(attempt => attempt.Target).HasMaxLength(1024).IsRequired();
            entity.HasIndex(attempt => attempt.OccurredAtUtcTicks);
        });

        modelBuilder.Entity<WebsiteRuleEntity>(entity =>
        {
            entity.HasKey(rule => rule.Id);
            entity.Property(rule => rule.Value).HasMaxLength(2048).IsRequired();
            entity.Property(rule => rule.Category).HasMaxLength(64);
            entity.HasIndex(rule => new { rule.Enabled, rule.Kind, rule.Value });
        });

        modelBuilder.Entity<YouTubeAllowanceEntity>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Kind).HasMaxLength(16).IsRequired();
            entity.Property(item => item.ContentId).HasMaxLength(128).IsRequired();
            entity.HasIndex(item => new { item.Kind, item.ContentId }).IsUnique();
        });

        modelBuilder.Entity<ApplicationSettingEntity>(entity =>
        {
            entity.HasKey(setting => setting.Key);
            entity.Property(setting => setting.Key).HasMaxLength(128);
            entity.Property(setting => setting.Value).HasMaxLength(4096).IsRequired();
        });

        modelBuilder.Entity<ScheduledSessionEntity>(entity =>
        {
            entity.HasKey(schedule => schedule.Id);
            entity.Property(schedule => schedule.Name).HasMaxLength(120).IsRequired();
            entity.Property(schedule => schedule.TimeZoneId).HasMaxLength(128).IsRequired();
            entity.HasIndex(schedule => schedule.Enabled);
        });

        modelBuilder.Entity<WebsiteUsageEntity>(entity =>
        {
            entity.HasKey(usage => usage.Id);
            entity.Property(usage => usage.Domain).HasMaxLength(253).IsRequired();
            entity.Property(usage => usage.Category).HasMaxLength(64).IsRequired();
            entity.HasIndex(usage => new { usage.BucketStartUtcTicks, usage.Domain });
        });

        modelBuilder.Entity<ProcessUsageEntity>(entity =>
        {
            entity.HasKey(usage => usage.Id);
            entity.Property(usage => usage.ExecutablePath).HasMaxLength(1024).IsRequired();
            entity.Property(usage => usage.Category).HasMaxLength(64).IsRequired();
            entity.HasIndex(usage => new { usage.BucketStartUtcTicks, usage.ExecutablePath });
        });
    }
}
