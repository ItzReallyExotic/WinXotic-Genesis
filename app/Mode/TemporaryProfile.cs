namespace GHelper.Mode;

// The saved AC, battery and USB-C selections remain untouched by a temporary session.
// A permanent selection revokes ownership, even when the same mode is selected again.
internal sealed class TemporaryProfile
{
    private Lease? active;
    internal int? Current => Volatile.Read(ref active)?.Profile;
    internal void Revoke() => Interlocked.Exchange(ref active, null)?.ReleaseBoost();

    internal IDisposable? Borrow(int profile, Func<int> saved, Func<int, bool> exists, Action<int, int> apply, Action? releaseBoost = null)
    {
        int before = saved();
        if (profile < 0 || before < 0 || profile == before || !exists(before) || !exists(profile)) return null;
        var lease = new Lease(this, profile, saved, exists, apply, releaseBoost);
        if (Interlocked.CompareExchange(ref active, lease, null) != null) return null;
        try
        {
            apply(before, profile);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private sealed class Lease(TemporaryProfile owner, int profile, Func<int> saved,
        Func<int, bool> exists, Action<int, int> apply, Action? releaseBoost) : IDisposable
    {
        internal void ReleaseBoost() => releaseBoost?.Invoke();
        internal int Profile => profile;
        public void Dispose()
        {
            if (Interlocked.CompareExchange(ref owner.active, null, this) != this) return;
            ReleaseBoost();
            int restore = saved();
            if (restore != Profile && exists(restore)) apply(Profile, restore);
        }
    }
}
