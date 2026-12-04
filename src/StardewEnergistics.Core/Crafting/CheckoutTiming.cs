namespace StardewEnergistics.Core.Crafting;

/// <summary>
/// When the host puts an online farmhand's crafting checkout back (docs/multiplayer-plan.md §6.2). Closing the
/// crafting page asks for a return a short delay later, so the farmhand's last crafts have synced. Opening the page
/// again before that cancels it: otherwise the late return empties the new checkout while the page is open, and
/// the farmhand's ingredients seem to vanish until they close and open it again.
/// </summary>
public sealed class CheckoutReturns
{
    private readonly int delayTicks;
    private readonly Dictionary<long, int> due = new();

    public CheckoutReturns(int delayTicks) => this.delayTicks = delayTicks;

    public int Count => due.Count;

    public bool IsPending(long player) => due.ContainsKey(player);

    /// <summary>The player closed their crafting page at <paramref name="now"/>.</summary>
    public void Closed(long player, int now) => due[player] = now + delayTicks;

    /// <summary>The player opened their crafting page again: the open fills a fresh checkout, so no late return.</summary>
    public bool Opened(long player) => due.Remove(player);

    /// <summary>Players whose return is due at <paramref name="now"/>; they're taken off the list.</summary>
    public IReadOnlyList<long> TakeDue(int now)
    {
        if (due.Count == 0)
            return Array.Empty<long>();
        var ready = due.Where(kv => now >= kv.Value).Select(kv => kv.Key).ToList();
        foreach (long player in ready)
            due.Remove(player);
        return ready;
    }

    public void Clear() => due.Clear();
}

/// <summary>
/// When a farmhand's crafting page may open on its checkout. The host's "ready" message can arrive before the game
/// has synced the checkout's items (or, the first time, the checkout itself), so the farmhand waits until it has
/// at least the stacks the host put in, or gives up waiting after a while and opens anyway.
/// </summary>
public static class CheckoutSync
{
    /// <param name="syncedStacks">Stacks in the farmhand's copy of the checkout, or null while it hasn't synced at all.</param>
    /// <param name="expectedStacks">Stacks the host put in.</param>
    /// <param name="waitedTicks">Ticks since the host's answer.</param>
    /// <param name="maxWaitTicks">Longest wait before opening with whatever is there.</param>
    public static bool Ready(int? syncedStacks, int expectedStacks, int waitedTicks, int maxWaitTicks) =>
        syncedStacks is { } n && n >= expectedStacks || waitedTicks >= maxWaitTicks;
}
