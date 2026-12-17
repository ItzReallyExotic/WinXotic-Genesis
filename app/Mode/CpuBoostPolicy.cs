namespace GHelper.Mode;

// Keep the active plan and both original indexes together. Never reactivate an old plan
// or replace a newer result from another controller during rollback.
internal sealed class CpuBoostPolicy(Func<Guid> active, Func<Guid, bool, int> read,
    Func<Guid, bool, int, bool> write, Func<Guid, bool> apply, BoostRecovery? journal = null)
{
    private readonly object gate = new();

    internal static bool Valid(int value) => value is >= 0 and <= 6;

    internal int Effective(PowerLineStatus source)
    {
        lock (gate)
        {
            if (source is not (PowerLineStatus.Online or PowerLineStatus.Offline)) return -1;
            var plan = active();
            if (plan == Guid.Empty) return -1;
            var value = read(plan, source == PowerLineStatus.Online);
            return Valid(value) && active() == plan ? value : -1;
        }
    }

    private sealed record Snapshot(Guid Plan, int Ac, int Dc, int? Applied = null);
    private Snapshot? borrowed;
    private bool interrupted;

    internal bool BeginTemporary()
    {
        lock (gate)
        {
            if (borrowed != null) return false;
            Guid plan = active();
            if (plan == Guid.Empty) return false;
            int ac = read(plan, true), dc = read(plan, false);
            if (!Valid(ac) || !Valid(dc) || active() != plan) return false;
            if (journal?.Begin() == false) return false;
            interrupted = false;
            borrowed = new(plan, ac, dc);
            return true;
        }
    }

    internal BoostRecoveryResult RecoverTemporary()
    {
        lock (gate)
        {
            if (borrowed != null) return BoostRecoveryResult.Unavailable;
            return journal?.Recover(change =>
            {
                if (change.Plan != active()) return false;
                int ac = read(change.Plan, true), dc = read(change.Plan, false);
                return change.Matches(ac, dc) && ChangePair(change.Plan, ac, dc, change.Ac, change.Dc);
            }) ?? BoostRecoveryResult.None;
        }
    }

    internal bool EndTemporary()
    {
        lock (gate)
        {
            var original = borrowed;
            borrowed = null;
            if (original == null) return true;
            bool restored = original.Applied == null && !interrupted;
            bool finished = false;
            try
            {
                if (!interrupted && original.Applied is int expected && active() == original.Plan)
                {
                    int ac = read(original.Plan, true), dc = read(original.Plan, false);
                    // A newer controller value is never replaced, even on just one power source.
                    restored = Valid(ac) && Valid(dc) && ChangePair(original.Plan, ac, dc,
                        ac == expected ? original.Ac : ac, dc == expected ? original.Dc : dc);
                }
            }
            finally { finished = journal?.Finish(restored) ?? restored; }
            return finished;
        }
    }

    internal bool TrySet(int value)
    {
        if (!Valid(value)) return false;
        lock (gate)
        {
            var plan = active();
            if (plan == Guid.Empty || (borrowed != null && borrowed.Plan != plan)) return false;
            int ac = read(plan, true), dc = read(plan, false);
            if (!Valid(ac) || !Valid(dc) || active() != plan) return false;
            if (borrowed is { } original && journal != null)
            {
                if (interrupted || ac != (original.Applied ?? original.Ac) || dc != (original.Applied ?? original.Dc)) return false;
                if (!journal.Prepare(new(plan, original.Ac, original.Dc, ac, dc, value))) return false;
                interrupted = true;
            }
            if (!ChangePair(plan, ac, dc, value, value))
            {
                if (interrupted && active() == plan && read(plan, true) == ac && read(plan, false) == dc)
                    interrupted = false;
                return false;
            }
            interrupted = false;
            if (borrowed != null) borrowed = borrowed with { Applied = value };
            return true;
        }
    }

    private bool ChangePair(Guid plan, int ac, int dc, int newAc, int newDc)
    {
        if (ac == newAc && dc == newDc) return active() == plan;
        bool wroteAc = false, wroteDc = false;
        bool Change(bool isAc, int before, ref bool wrote)
        {
            int value = isAc ? newAc : newDc;
            if (active() != plan || read(plan, isAc) != before) return false;
            if (before == value) return true;
            return wrote = write(plan, isAc, value);
        }
        if (Change(true, ac, ref wroteAc) && Change(false, dc, ref wroteDc) &&
            active() == plan && apply(plan) && read(plan, true) == newAc &&
            read(plan, false) == newDc && active() == plan) return true;

        bool restored = false;
        if (wroteAc && read(plan, true) == newAc) restored |= write(plan, true, ac);
        if (wroteDc && read(plan, false) == newDc) restored |= write(plan, false, dc);
        if (restored && active() == plan) apply(plan);
        return false;
    }
}

// Controller navigation updates SelectedIndex directly. Only suppress our own refresh events.
internal sealed class CpuBoostSelector(ComboBox control)
{
    private bool refreshing;
    internal bool UserChoice => !refreshing && CpuBoostPolicy.Valid(control.SelectedIndex);

    internal void Refresh(int value)
    {
        refreshing = true;
        try
        {
            bool supported = CpuBoostPolicy.Valid(value) && value < control.Items.Count;
            control.Enabled = supported;
            control.SelectedIndex = supported ? value : -1;
        }
        finally { refreshing = false; }
    }
}
