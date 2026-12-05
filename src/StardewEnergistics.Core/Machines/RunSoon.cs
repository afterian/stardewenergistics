namespace StardewEnergistics.Core.Machines;

/// <summary>
/// When the host runs Machine Links between the usual 10-minute passes: shortly after a machine is placed or a Link
/// is added, changed or re-placed, so a new chain of machines starts at once instead of seeming dead until the next
/// tick (players broke and re-placed machines thinking they were stuck). Several changes close together make one run,
/// and runs are spaced out so placing a long row of machines doesn't run every Link on every placement.
/// </summary>
public sealed class RunSoon
{
    private readonly int delayTicks;
    private readonly int minGapTicks;
    private int? due;
    private int? lastRun;

    /// <param name="delayTicks">Wait after a change, so modData and other players' changes have synced.</param>
    /// <param name="minGapTicks">Shortest time between two runs.</param>
    public RunSoon(int delayTicks, int minGapTicks)
    {
        this.delayTicks = delayTicks;
        this.minGapTicks = minGapTicks;
    }

    public bool Pending => due != null;

    /// <summary>Something changed at <paramref name="now"/>: run once the delay (and the gap since the last run) has passed.</summary>
    public void Request(int now)
    {
        int at = now + delayTicks;
        if (lastRun is { } last)
            at = Math.Max(at, last + minGapTicks);
        if (due is not { } d || at > d)
            due = at; // later changes push the run back, so a burst of placements makes one run after the last
    }

    /// <summary>True (once) when a requested run is due at <paramref name="now"/>.</summary>
    public bool TakeDue(int now)
    {
        if (due is not { } d || now < d)
            return false;
        due = null;
        lastRun = now;
        return true;
    }

    /// <summary>A regular pass ran at <paramref name="now"/>; it covers anything requested before it.</summary>
    public void Ran(int now)
    {
        due = null;
        lastRun = now;
    }

    public void Clear()
    {
        due = null;
        lastRun = null;
    }
}
