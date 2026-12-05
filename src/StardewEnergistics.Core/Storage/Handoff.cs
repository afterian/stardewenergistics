namespace StardewEnergistics.Core.Storage;

/// <summary>
/// How items with their own state (flavoured jams and wines, enchanted tools, rings…) travel between an online
/// farmhand and the host's storage. Such items can't be rebuilt from an ID and a count, so they move as real items
/// through two of the game's global inventories per farmhand, which the game syncs like a Junimo Chest:
/// <list type="bullet">
/// <item><b>To host:</b> only the farmhand adds (an item to store); only the host takes out.</item>
/// <item><b>To player:</b> only the host adds (an item taken out, or one that didn't fit); only the farmhand takes out.</item>
/// </list>
/// Only the host creates the boxes: one a farmhand created would be a local copy the host never sees.
/// </summary>
public static class Handoff
{
    /// <summary>How long the host waits for a farmhand's item to sync into the box before answering anyway.</summary>
    public const int MaxWaitTicks = 60 * 5;

    /// <summary>
    /// Whether the host should store what's in a farmhand's box now: once the item the farmhand said it sent has
    /// synced, or after waiting long enough (it then answers, and anything that arrives later goes back to the player).
    /// </summary>
    public static bool HostReady(IEnumerable<string> inBox, string expectedId, int waitedTicks) =>
        inBox.Contains(expectedId) || waitedTicks >= MaxWaitTicks;

    /// <summary>How long a farmhand's box may hold items no request is waiting for before they go back to the player.</summary>
    public const int OrphanTicks = 60 * 10;

    /// <summary>Whether stray items in a farmhand's box (from a request the host already answered) go back now.</summary>
    public static bool ReturnOrphans(bool anyPending, int? strayFor) =>
        !anyPending && strayFor is { } t && t >= OrphanTicks;
}
