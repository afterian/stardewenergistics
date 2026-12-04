namespace StardewEnergistics.Core.Storage;

/// <summary>What the network does with a linked chest.</summary>
public enum ChestMode
{
    /// <summary>The chest is part of network storage: the Terminal stores into it and takes from it (default).</summary>
    Storage,
    /// <summary>Every 10 minutes the network pulls items out of the chest into storage. The chest isn't storage itself.</summary>
    Pull,
    /// <summary>Every 10 minutes the network keeps the listed items stocked in the chest. The chest isn't storage itself.</summary>
    Push,
}

/// <summary>One listed item on a Chest Link (any quality). <paramref name="Amount"/> is how many Push keeps in the chest.</summary>
public sealed record ChestFilterRule(string QualifiedId, int Amount);

/// <summary>
/// A Chest Link's settings. The list means, per mode: Storage, only these items go in, and they go here before disks
/// (empty = anything, after disks); Pull, only these items are pulled (empty = everything); Push, keep this many of
/// each in the chest (empty = nothing to do).
/// </summary>
public sealed record ChestLinkSettings(ChestMode Mode, IReadOnlyList<ChestFilterRule> Filter)
{
    public const int MaxFilter = 8;
    public const int MaxAmount = 9999;

    public static readonly ChestLinkSettings New = new(ChestMode.Storage, Array.Empty<ChestFilterRule>());

    /// <summary>Whether the list lets this item in (an empty list lets everything in).</summary>
    public bool Allows(string qualifiedId) => Filter.Count == 0 || Lists(qualifiedId);

    /// <summary>Whether this item is on the list.</summary>
    public bool Lists(string qualifiedId) => Filter.Any(f => f.QualifiedId == qualifiedId);

    /// <summary>The next mode when the mode button is pressed.</summary>
    public static ChestMode Next(ChestMode mode) => mode switch
    {
        ChestMode.Storage => ChestMode.Pull,
        ChestMode.Pull => ChestMode.Push,
        _ => ChestMode.Storage,
    };
}

/// <summary>Plans what a Push chest takes from storage. Game-independent so it can be unit tested.</summary>
public static class ChestPush
{
    /// <summary>
    /// How many of each stored variant (quality, flavour) of <paramref name="rule"/>'s item to move so the chest holds
    /// <see cref="ChestFilterRule.Amount"/>: the best-stocked variant first, at most <paramref name="maxStack"/> per move.
    /// </summary>
    public static List<(ItemKey Key, int Count)> Plan(ChestFilterRule rule, long inChest, IEnumerable<(ItemKey Key, long Count)> stored, int maxStack = 999)
    {
        var moves = new List<(ItemKey, int)>();
        long need = rule.Amount - inChest;
        if (need <= 0 || maxStack <= 0)
            return moves;
        foreach (var (key, count) in stored.Where(s => s.Key.QualifiedId == rule.QualifiedId && s.Count > 0)
                     .OrderByDescending(s => s.Count).ThenBy(s => s.Key.Quality))
        {
            long left = count;
            while (need > 0 && left > 0)
            {
                int n = (int)Math.Min(Math.Min(need, left), maxStack);
                moves.Add((key, n));
                need -= n;
                left -= n;
            }
            if (need <= 0)
                break;
        }
        return moves;
    }
}
