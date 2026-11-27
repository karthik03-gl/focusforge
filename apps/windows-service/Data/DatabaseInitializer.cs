using Microsoft.EntityFrameworkCore;

namespace FocusForge.Service.Data;

public sealed class DatabaseInitializer(
    IDbContextFactory<FocusForgeDbContext> contextFactory,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("FocusForge database is ready");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

