using FocusForge.Contracts;
using FocusForge.Service.Policy;

namespace FocusForge.Service.Enforcement;

public sealed class WebsiteEnforcementWorker(
    PolicyState policyState,
    HostsFilePolicyWriter hostsWriter,
    ServiceHealthState health,
    ILogger<WebsiteEnforcementWorker> logger) : BackgroundService
{
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(2);
    private long _lastRevision = long.MinValue;
    private bool _lastSessionActive;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using var timer = new PeriodicTimer(SyncInterval);
            do
            {
                var snapshot = policyState.Current;
                if (_lastRevision != snapshot.Revision || _lastSessionActive != snapshot.SessionActive)
                {
                    if (Apply(snapshot))
                    {
                        _lastRevision = snapshot.Revision;
                        _lastSessionActive = snapshot.SessionActive;
                    }
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            try { hostsWriter.Apply(new PolicySnapshot(0, false, [])); }
            catch (Exception exception) { logger.LogError(exception, "Could not remove FocusForge hosts entries during shutdown"); }
        }
    }

    private bool Apply(PolicySnapshot snapshot)
    {
        try
        {
            if (hostsWriter.Apply(snapshot))
            {
                var count = HostsFilePolicyWriter.BuildBlockedDomains(snapshot).Count;
                logger.LogInformation("Applied device-wide website policy with {DomainCount} host names", count);
            }
            return true;
        }
        catch (Exception exception)
        {
            health.Error($"Device-wide website enforcement failed: {exception.Message}");
            logger.LogError(exception, "Device-wide website enforcement failed");
            return false;
        }
    }
}
