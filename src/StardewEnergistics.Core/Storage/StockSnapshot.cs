namespace StardewEnergistics.Core.Storage;

/// <summary>
/// A copy of what a network holds at one moment, by item and quality. Online farmhands plan autocraft jobs on it
/// (the host re-plans on its real storage when the job starts, so a stale copy can't use items that are gone).
/// </summary>
public sealed class StockSnapshot : IStockView
{
    private readonly Dictionary<ItemKey, long> counts = new();

    public StockSnapshot(IEnumerable<(ItemKey Key, long Count)> rows)
    {
        foreach (var (key, count) in rows)
            if (count > 0)
                counts[key] = counts.TryGetValue(key, out long n) ? n + count : count;
    }

    public long Count(ItemKey k) => counts.TryGetValue(k, out long n) ? n : 0;

    public IEnumerable<(ItemKey Key, long Count)> All() => counts.Select(kv => (kv.Key, kv.Value));
}
