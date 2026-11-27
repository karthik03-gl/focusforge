using FocusForge.Service.Data;
using FocusForge.Service.Enforcement;
using FocusForge.Service.Policy;
using Microsoft.EntityFrameworkCore;

namespace FocusForge.Service.Scheduling;

public sealed class SchedulerWorker(
    IDbContextFactory<FocusForgeDbContext> contextFactory,
    PolicyStore policyStore,
    PolicyState policy,
    ServiceHealthState health,
    ILogger<SchedulerWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await StartDueSchedulesAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled-session check failed");
            }
            await timer.WaitForNextTickAsync(stoppingToken);
        }
    }

    private async Task StartDueSchedulesAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var schedules = await context.ScheduledSessions
            .Where(item => item.Enabled)
            .ToListAsync(cancellationToken);
        foreach (var schedule in schedules)
        {
            TimeZoneInfo timeZone;
            try { timeZone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId); }
            catch (TimeZoneNotFoundException) { continue; }
            catch (InvalidTimeZoneException) { continue; }

            var localNow = TimeZoneInfo.ConvertTime(nowUtc, timeZone).DateTime;
            foreach (var date in new[] { localNow.Date, localNow.Date.AddDays(-1) })
            {
                if ((schedule.DaysOfWeekMask & (1 << (int)date.DayOfWeek)) == 0) continue;
                var localStart = DateTime.SpecifyKind(date.AddMinutes(schedule.StartMinuteOfDay), DateTimeKind.Unspecified);
                if (timeZone.IsInvalidTime(localStart)) continue;
                var localEnd = localStart.AddMinutes(schedule.DurationMinutes);
                if (localNow < localStart || localNow >= localEnd) continue;
                var startUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone);
                if (schedule.LastStartedAtUtcTicks is long lastStarted && lastStarted >= startUtc.Ticks) continue;
                var nowTicks = nowUtc.UtcTicks;
                var active = await context.FocusSessions.AnyAsync(
                    item => item.StartsAtUtcTicks <= nowTicks && item.EndsAtUtcTicks > nowTicks,
                    cancellationToken);
                if (active) continue;
                var endUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(localEnd, DateTimeKind.Unspecified), timeZone);
                context.FocusSessions.Add(new FocusSessionEntity
                {
                    Id = Guid.NewGuid(), Name = schedule.Name, StartsAtUtcTicks = nowTicks,
                    EndsAtUtcTicks = endUtc.Ticks, Locked = schedule.Locked, UpdatedAtUtcTicks = nowTicks
                });
                schedule.LastStartedAtUtcTicks = nowTicks;
                schedule.UpdatedAtUtcTicks = nowTicks;
                await context.SaveChangesAsync(cancellationToken);
                var snapshot = await policyStore.LoadAsync(nowUtc, cancellationToken);
                policy.Replace(snapshot);
                health.PolicyRefreshed(snapshot.Revision);
                logger.LogInformation("Scheduled session {ScheduleId} started", schedule.Id);
                break;
            }
        }
    }
}
