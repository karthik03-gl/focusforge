using FocusForge.Contracts;

namespace FocusForge.Service.Policy;

public sealed class PolicyState
{
    private PolicySnapshot _current = new(0, false, []);

    public PolicySnapshot Current => Volatile.Read(ref _current);

    public void Replace(PolicySnapshot snapshot) =>
        Interlocked.Exchange(ref _current, snapshot);
}

