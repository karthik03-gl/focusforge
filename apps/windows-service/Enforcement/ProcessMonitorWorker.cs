using System.Diagnostics;
using FocusForge.Contracts;
using FocusForge.Service.Policy;

namespace FocusForge.Service.Enforcement;

public sealed class ProcessMonitorWorker(
    PolicyEngine policyEngine,
    PolicyStore policyStore,
    PolicyState policyState,
    SystemProcessGuard systemProcessGuard,
    ServiceHealthState health,
    ILogger<ProcessMonitorWorker> logger) : BackgroundService
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PolicyRefreshInterval = TimeSpan.FromSeconds(2);
    private DateTimeOffset _nextPolicyRefresh = DateTimeOffset.MinValue;
    private HashSet<ProcessIdentity> _previousScan = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ScanInterval);
        do
        {
            try
            {
                await RefreshPolicyWhenDueAsync(stoppingToken);
                await ScanProcessesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                health.Error(exception.Message);
                logger.LogError(exception, "Process enforcement iteration failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RefreshPolicyWhenDueAsync(CancellationToken cancellationToken)
    {
        if (DateTimeOffset.UtcNow < _nextPolicyRefresh) return;
        var snapshot = await policyStore.LoadAsync(DateTimeOffset.UtcNow, cancellationToken);
        var previous = policyState.Current;
        policyState.Replace(snapshot);
        if (previous.Revision != snapshot.Revision || previous.SessionActive != snapshot.SessionActive)
            _previousScan.Clear();
        health.PolicyRefreshed(snapshot.Revision);
        _nextPolicyRefresh = DateTimeOffset.UtcNow + PolicyRefreshInterval;
    }

    private async Task ScanProcessesAsync(CancellationToken cancellationToken)
    {
        var currentScan = new HashSet<ProcessIdentity>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                var observed = TryObserve(process);
                if (observed is null) continue;
                currentScan.Add(observed);
                if (_previousScan.Contains(observed)) continue;

                var snapshot = policyState.Current;
                var decision = policyEngine.DecideApplication(
                    observed.ExecutablePath,
                    snapshot,
                    systemProcessGuard.IsProtected(observed.ExecutablePath));
                if (decision.Action != RuleAction.Block) continue;

                if (!TryTerminateSameProcess(observed)) continue;
                health.BlockRecorded();
                await policyStore.RecordBlockedAttemptAsync(
                    observed.ExecutablePath,
                    decision.RuleId,
                    cancellationToken);
                logger.LogInformation(
                    "Blocked configured application at {ExecutablePath} (rule {RuleId})",
                    observed.ExecutablePath,
                    decision.RuleId);
            }
        }

        _previousScan = currentScan;
        health.ProcessScanCompleted();
    }

    private static ProcessIdentity? TryObserve(Process process)
    {
        try
        {
            var path = process.MainModule?.FileName;
            return string.IsNullOrWhiteSpace(path)
                ? null
                : new(process.Id, process.StartTime.ToUniversalTime(), Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or NotSupportedException)
        {
            return null;
        }
    }

    private static bool TryTerminateSameProcess(ProcessIdentity observed)
    {
        try
        {
            using var current = Process.GetProcessById(observed.ProcessId);
            var currentPath = current.MainModule?.FileName;
            if (current.StartTime.ToUniversalTime() != observed.StartTimeUtc
                || string.IsNullOrWhiteSpace(currentPath)
                || !string.Equals(
                    Path.GetFullPath(currentPath),
                    observed.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            current.Kill(entireProcessTree: false);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
            or InvalidOperationException
            or System.ComponentModel.Win32Exception
            or NotSupportedException)
        {
            return false;
        }
    }

    private sealed record ProcessIdentity(int ProcessId, DateTime StartTimeUtc, string ExecutablePath);
}
