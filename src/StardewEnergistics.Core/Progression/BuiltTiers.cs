namespace StardewEnergistics.Core.Progression;

/// <summary>
/// Which tiers each player has built, as stored in the farm's modData (the host writes it, everyone reads it).
/// In multiplayer each player earns their own tiers: a tier built on a network counts for that network's owner
/// (and, for a group joined across players, for every owner in it), never for the whole farm.
/// </summary>
public static class BuiltTiers
{
    /// <summary>Parses a comma-separated list of tier numbers; bad entries are skipped.</summary>
    public static HashSet<TierId> Parse(string? raw)
    {
        var set = new HashSet<TierId>();
        if (string.IsNullOrWhiteSpace(raw))
            return set;
        foreach (string part in raw.Split(','))
            if (int.TryParse(part.Trim(), out int n) && Enum.IsDefined(typeof(TierId), n))
                set.Add((TierId)n);
        return set;
    }

    /// <summary>The comma-separated form, lowest tier first.</summary>
    public static string Format(IEnumerable<TierId> tiers) =>
        string.Join(",", tiers.Distinct().Select(t => (int)t).OrderBy(n => n));

    /// <summary>The farm modData key holding one player's built tiers.</summary>
    public static string KeyFor(string baseKey, long playerId) => $"{baseKey}/{playerId}";

    /// <summary>
    /// Adds a tier to a stored list. Returns the new text, or null if the tier was already there (nothing to write).
    /// </summary>
    public static string? With(string? raw, TierId tier)
    {
        var set = Parse(raw);
        return set.Add(tier) ? Format(set) : null;
    }

    /// <summary>
    /// Upgrade from saves where built tiers were farm-wide: every player known to the save keeps them
    /// (merged with anything already recorded for them). Returns the per-player values to write.
    /// </summary>
    public static Dictionary<long, string> SplitLegacy(string? legacy, IEnumerable<long> players, Func<long, string?> current)
    {
        var result = new Dictionary<long, string>();
        var old = Parse(legacy);
        if (old.Count == 0)
            return result;
        foreach (long id in players.Distinct())
        {
            var set = Parse(current(id));
            int before = set.Count;
            set.UnionWith(old);
            if (set.Count != before)
                result[id] = Format(set);
        }
        return result;
    }
}
