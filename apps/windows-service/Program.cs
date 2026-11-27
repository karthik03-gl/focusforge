using FocusForge.Service.Data;
using FocusForge.Service.Enforcement;
using FocusForge.Service.Ipc;
using FocusForge.Service.Policy;
using FocusForge.Service.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = Host.CreateApplicationBuilder(args);
if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
{
    builder.Services.AddWindowsService(options => options.ServiceName = "FocusForgeService");
}

var dataDirectory = builder.Configuration["FocusForge:DataDirectory"];
if (string.IsNullOrWhiteSpace(dataDirectory))
{
    dataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusForge");
}

dataDirectory = Path.GetFullPath(dataDirectory);
Directory.CreateDirectory(dataDirectory);
var databasePath = Path.Combine(dataDirectory, "focusforge.db");
builder.Services.AddSingleton(new DatabasePaths(databasePath, Path.Combine(dataDirectory, "backups")));

builder.Services.AddDbContextFactory<FocusForgeDbContext>(options =>
    options.UseSqlite($"Data Source={databasePath};Cache=Shared"));
builder.Services.AddSingleton<PolicyEngine>();
builder.Services.AddSingleton<SystemProcessGuard>();
builder.Services.AddSingleton<PolicyState>();
builder.Services.AddSingleton<ServiceHealthState>();
builder.Services.AddSingleton<PolicyStore>();
builder.Services.AddHostedService<DatabaseInitializer>();
builder.Services.AddHostedService<DatabaseBackupWorker>();
builder.Services.AddHostedService<BlocklistUpdateWorker>();
builder.Services.AddHostedService<ProcessMonitorWorker>();
builder.Services.AddHostedService<SchedulerWorker>();
builder.Services.AddHostedService<PipeServerWorker>();

await builder.Build().RunAsync();
