using FocusForge.Service.Data;
using FocusForge.Service.Enforcement;
using Microsoft.EntityFrameworkCore;

namespace FocusForge.Service.Policy;

public sealed class BlocklistUpdateWorker(
    IDbContextFactory<FocusForgeDbContext> contextFactory,
    PolicyStore policyStore,
    PolicyState policy,
    ServiceHealthState health,
    ILogger<BlocklistUpdateWorker> logger) : BackgroundService
{
    private const string AdultSource =
        "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts";
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { UserAgent = { new("FocusForge", "0.1") } }
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            await UpdateIfDueAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task UpdateIfDueAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await context.ApplicationSettings.AsNoTracking()
            .Where(item => item.Key == "category.adult.enabled"
                || item.Key == "managed.adult.lastSuccessUtcTicks")
            .ToDictionaryAsync(item => item.Key, item => item.Value, cancellationToken);
        if (!settings.TryGetValue("category.adult.enabled", out var enabledValue)
            || !bool.TryParse(enabledValue, out var enabled) || !enabled) return;
        if (settings.TryGetValue("managed.adult.lastSuccessUtcTicks", out var lastValue)
            && long.TryParse(lastValue, out var lastTicks)
            && DateTimeOffset.UtcNow - new DateTimeOffset(lastTicks, TimeSpan.Zero) < TimeSpan.FromDays(7)) return;

        try
        {
            using var response = await Http.GetAsync(AdultSource, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 10_000_000)
                throw new InvalidOperationException("Managed blocklist exceeded the 10 MB safety limit.");
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (content.Length > 10_000_000)
                throw new InvalidOperationException("Managed blocklist exceeded the 10 MB safety limit.");
            var domains = BlocklistParser.ParseDomains(content, 3_000);
            if (domains.Count < 1_000)
                throw new InvalidOperationException("Managed blocklist failed minimum-size validation.");
            await policyStore.ReplaceManagedCategoryAsync("adult", domains, AdultSource, cancellationToken);
            var snapshot = await policyStore.LoadAsync(DateTimeOffset.UtcNow, cancellationToken);
            policy.Replace(snapshot);
            health.PolicyRefreshed(snapshot.Revision);
            logger.LogInformation("Updated managed adult blocklist with {Count} domains", domains.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Managed adult blocklist update failed; last valid rules remain active");
            await policyStore.RecordManagedUpdateFailureAsync("adult", exception.Message, cancellationToken);
        }
    }
}
