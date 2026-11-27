using Microsoft.Data.Sqlite;

namespace FocusForge.Service.Data;

public sealed class DatabaseBackupWorker(
    DatabasePaths paths,
    ILogger<DatabaseBackupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(paths.BackupDirectory);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));
        do
        {
            try { await BackupIfNeededAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogWarning(exception, "FocusForge database backup failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task BackupIfNeededAsync(CancellationToken cancellationToken)
    {
        var backupPath = Path.Combine(paths.BackupDirectory, $"focusforge-{DateTime.UtcNow:yyyy-MM-dd}.db");
        if (File.Exists(backupPath)) return;
        await using var source = new SqliteConnection($"Data Source={paths.DatabaseFile};Mode=ReadOnly");
        await using var destination = new SqliteConnection($"Data Source={backupPath}");
        await source.OpenAsync(cancellationToken);
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
        logger.LogInformation("Created daily local database backup {BackupFile}", Path.GetFileName(backupPath));

        foreach (var oldBackup in new DirectoryInfo(paths.BackupDirectory)
                     .EnumerateFiles("focusforge-*.db")
                     .OrderByDescending(file => file.Name)
                     .Skip(7))
        {
            oldBackup.Delete();
        }
    }
}
