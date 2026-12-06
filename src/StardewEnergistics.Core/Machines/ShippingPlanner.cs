namespace StardewEnergistics.Core.Machines;

/// <summary>One stored stack a Shipping Link could ship: its item ID, quality and how many there are.</summary>
public sealed record ShipRow(string QualifiedId, int Quality, long Count);

/// <summary>
/// Works out what a Shipping Link ships tonight. An item on its list means every flavour of that item
/// ("Jelly" ships Blackberry Jelly, Apple Jelly…), and every quality unless the rule says otherwise.
/// The keep-back amount counts all of them together; lower qualities ship first, so the best is what's kept.
/// </summary>
public static class ShippingPlanner
{
    /// <returns>How many to ship from each row, in the same order as <paramref name="rows"/>.</returns>
    public static long[] Plan(LinkSettings s, IReadOnlyList<ShipRow> rows)
    {
        var ship = new long[rows.Count];
        if (!s.Configured)
            return ship;

        var done = new HashSet<string>();
        foreach (var rule in s.Inputs)
        {
            string id = rule.Item.QualifiedId;
            if (!done.Add(id + (rule.AnyQuality ? "" : "#" + rule.Item.Quality)))
                continue;
            var matching = Enumerable.Range(0, rows.Count)
                .Where(i => rows[i].QualifiedId == id && (rule.AnyQuality || rows[i].Quality == rule.Item.Quality) && ship[i] < rows[i].Count)
                .OrderBy(i => rows[i].Quality)
                .ToList();
            long total = matching.Sum(i => rows[i].Count - ship[i]);
            long keep = s.KeepBack.Where(k => k.Item.QualifiedId == id).Select(k => k.Amount).DefaultIfEmpty(0).Max();
            long left = Math.Max(0, total - keep);
            foreach (int i in matching)
            {
                if (left <= 0)
                    break;
                long n = Math.Min(left, rows[i].Count - ship[i]);
                ship[i] += n;
                left -= n;
            }
        }
        return ship;
    }
}
