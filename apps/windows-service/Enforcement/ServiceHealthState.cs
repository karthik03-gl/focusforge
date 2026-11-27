using FocusForge.Contracts;

namespace FocusForge.Service.Enforcement;

public sealed class ServiceHealthState
{
    private readonly DateTimeOffset _startedAtUtc = DateTimeOffset.UtcNow;
    private long _lastPolicyRefreshTicks;
    private long _lastProcessScanTicks;
    private long _policyRevision;
    private int _blockedAttempts;
    private string? _lastError;

    public void PolicyRefreshed(long revision)
    {
        Interlocked.Exchange(ref _policyRevision, revision);
        Interlocked.Exchange(ref _lastPolicyRefreshTicks, DateTimeOffset.UtcNow.UtcTicks);
    }

    public void ProcessScanCompleted() =>
        Interlocked.Exchange(ref _lastProcessScanTicks, DateTimeOffset.UtcNow.UtcTicks);

    public void BlockRecorded() => Interlocked.Increment(ref _blockedAttempts);
    public void Error(string message) => Volatile.Write(ref _lastError, message);

    public ServiceHealthContract Snapshot() => new(
        Volatile.Read(ref _lastError) is null ? "healthy" : "degraded",
        _startedAtUtc,
        FromTicks(Interlocked.Read(ref _lastPolicyRefreshTicks)),
        FromTicks(Interlocked.Read(ref _lastProcessScanTicks)),
        Interlocked.Read(ref _policyRevision),
        Volatile.Read(ref _blockedAttempts),
        Volatile.Read(ref _lastError));

    private static DateTimeOffset FromTicks(long ticks) =>
        ticks == 0 ? DateTimeOffset.UnixEpoch : new DateTimeOffset(ticks, TimeSpan.Zero);
}

