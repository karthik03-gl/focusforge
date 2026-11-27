using FocusForge.Service.Data;
using FocusForge.Service.Enforcement;
using FocusForge.Service.Ipc;
using FocusForge.Service.Policy;
using FocusForge.Service.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;

if (args.Contains("--cleanup-hosts", StringComparer.OrdinalIgnoreCase))
{
    var cleanupDataDirectory = Environment.GetEnvironmentVariable("FocusForge__DataDirectory");
    if (string.IsNullOrWhiteSpace(cleanupDataDirectory))
    {
        cleanupDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "FocusForge");
    }
    var cleanupHostsPath = Environment.GetEnvironmentVariable("FocusForge__HostsFilePath");
    if (string.IsNullOrWhiteSpace(cleanupHostsPath))
    {
        cleanupHostsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "drivers", "etc", "hosts");
    }
    var cleanupWriter = new HostsFilePolicyWriter(
        Path.GetFullPath(cleanupHostsPath),
        Path.Combine(Path.GetFullPath(cleanupDataDirectory), "hosts.before-focusforge"));
    cleanupWriter.Apply(new FocusForge.Contracts.PolicySnapshot(0, false, []));
    return;
}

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
var hostsFilePath = builder.Configuration["FocusForge:HostsFilePath"];
if (string.IsNullOrWhiteSpace(hostsFilePath))
{
    hostsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");
}
builder.Services.AddSingleton(new HostsFilePolicyWriter(
    Path.GetFullPath(hostsFilePath),
    Path.Combine(dataDirectory, "hosts.before-focusforge")));
builder.Services.AddHostedService<DatabaseInitializer>();
builder.Services.AddHostedService<DatabaseBackupWorker>();
builder.Services.AddHostedService<BlocklistUpdateWorker>();
builder.Services.AddHostedService<ProcessMonitorWorker>();
builder.Services.AddHostedService<WebsiteEnforcementWorker>();
builder.Services.AddHostedService<SchedulerWorker>();
builder.Services.AddHostedService<PipeServerWorker>();

await builder.Build().RunAsync();
