namespace StardewEnergistics.Core.Storage;

/// <summary>How the Terminal orders what it shows.</summary>
public enum TerminalSort
{
    /// <summary>A to Z, then quality.</summary>
    NameAz,
    /// <summary>Z to A, then quality.</summary>
    NameZa,
    /// <summary>Biggest stacks first.</summary>
    MostFirst,
    /// <summary>Smallest stacks first.</summary>
    FewestFirst,
}

/// <summary>Item types the Terminal can filter and group by, in the order groups are shown.</summary>
public enum ItemGroup
{
    Crops,
    Forage,
    AnimalProducts,
    ArtisanGoods,
    Cooking,
    Fish,
    Minerals,
    Resources,
    SeedsAndFertilizer,
    ToolsAndGear,
    CraftedAndMachines,
    Other,
}

/// <summary>One stored row as the Terminal sees it. <paramref name="Category"/> is Stardew's item category number.</summary>
/// <param name="SearchText">Extra words the search also matches, such as the game's category name ("Artisan Goods").</param>
public sealed record TerminalEntry(string Name, int Category, int Quality, long Count, string SearchText = "");

/// <summary>The player's view choices: sort, filter (null = everything), grouping, and search text.</summary>
public sealed record TerminalViewOptions(TerminalSort Sort = TerminalSort.NameAz, ItemGroup? Filter = null, bool Grouped = false, string Search = "")
{
    public static readonly TerminalViewOptions Default = new();

    /// <summary>Sort, filter and grouping as a short string kept on the player (search isn't kept).</summary>
    public string Encode() => $"{Sort}|{(Filter?.ToString() ?? "All")}|{(Grouped ? 1 : 0)}";

    /// <summary>Reads <see cref="Encode"/>'s string; anything unreadable falls back to the default.</summary>
    public static TerminalViewOptions Decode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Default;
        string[] parts = text.Split('|');
        var sort = parts.Length > 0 && Enum.TryParse(parts[0], out TerminalSort s) && Enum.IsDefined(s) ? s : TerminalSort.NameAz;
        ItemGroup? filter = parts.Length > 1 && Enum.TryParse(parts[1], out ItemGroup g) && Enum.IsDefined(g) ? g : null;
        bool grouped = parts.Length > 2 && parts[2] == "1";
        return new TerminalViewOptions(sort, filter, grouped);
    }

    /// <summary>The next sort in the cycle the Sort button steps through.</summary>
    public TerminalViewOptions NextSort() => this with { Sort = (TerminalSort)(((int)Sort + 1) % Enum.GetValues<TerminalSort>().Length) };

    /// <summary>The next filter: All, then each group in order, then All again. <paramref name="present"/> limits it to groups in storage.</summary>
    public TerminalViewOptions NextFilter(IReadOnlyCollection<ItemGroup>? present = null, bool back = false)
    {
        var cycle = new List<ItemGroup?> { null };
        cycle.AddRange(Enum.GetValues<ItemGroup>().Where(g => present == null || present.Contains(g) || g == Filter).Cast<ItemGroup?>());
        int at = cycle.IndexOf(Filter);
        int next = ((at < 0 ? 0 : at) + (back ? -1 : 1) + cycle.Count) % cycle.Count;
        return this with { Filter = cycle[next] };
    }
}

/// <summary>One line of the Terminal grid: a group heading, or up to a row's worth of entry indices.</summary>
public sealed record TerminalLine(ItemGroup? Header, int HeaderCount, IReadOnlyList<int> Items)
{
    public bool IsHeader => Header != null;
}

/// <summary>
/// Search, filter, sort and grouping for the Terminal's Storage screen. Works on plain entries so it can be tested
/// without the game; the menu maps entries back to its rows by index.
/// </summary>
public static class TerminalView
{
    /// <summary>The item type a Stardew category number belongs to.</summary>
    public static ItemGroup GroupOf(int category) => category switch
    {
        -75 or -79 or -80 => ItemGroup.Crops,                         // vegetables, fruit, flowers
        -81 => ItemGroup.Forage,                                      // greens and forage
        -5 or -6 or -14 or -18 => ItemGroup.AnimalProducts,           // eggs, milk, meat, wool and feathers
        -26 or -27 => ItemGroup.ArtisanGoods,                         // artisan goods, tapper syrups
        -7 or -25 => ItemGroup.Cooking,                               // dishes, cooking ingredients
        -4 or -21 or -22 or -23 => ItemGroup.Fish,                    // fish, bait, tackle, fish-shop items
        -2 or -12 => ItemGroup.Minerals,                              // gems, minerals
        -15 or -16 or -17 or -20 or -28 => ItemGroup.Resources,       // bars and ores, wood and stone, junk, monster loot
        -74 or -19 => ItemGroup.SeedsAndFertilizer,
        -95 or -96 or -97 or -98 or -99 or -100 or -101 or -29 => ItemGroup.ToolsAndGear, // hats, rings, boots, weapons, tools, clothes, trinkets
        -8 or -9 or -24 => ItemGroup.CraftedAndMachines,              // crafted items, big craftables, furniture
        _ => ItemGroup.Other,
    };

    /// <summary>True if every word of <paramref name="search"/> is in the entry's name or search text (case-insensitive).</summary>
    public static bool Matches(TerminalEntry entry, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return true;
        foreach (string word in search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!entry.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                && !entry.SearchText.Contains(word, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>Indices of the entries to show, filtered and in display order (grouped first by type when grouping is on).</summary>
    public static IReadOnlyList<int> Arrange(IReadOnlyList<TerminalEntry> entries, TerminalViewOptions options)
    {
        var picked = Enumerable.Range(0, entries.Count)
            .Where(i => Matches(entries[i], options.Search))
            .Where(i => options.Filter == null || GroupOf(entries[i].Category) == options.Filter);

        IOrderedEnumerable<int> ordered = options.Grouped
            ? picked.OrderBy(i => GroupOf(entries[i].Category)).ThenBy(i => 0)
            : picked.OrderBy(i => 0);

        var names = StringComparer.CurrentCultureIgnoreCase;
        ordered = options.Sort switch
        {
            TerminalSort.NameZa => ordered.ThenByDescending(i => entries[i].Name, names).ThenBy(i => entries[i].Quality),
            TerminalSort.MostFirst => ordered.ThenByDescending(i => entries[i].Count).ThenBy(i => entries[i].Name, names).ThenBy(i => entries[i].Quality),
            TerminalSort.FewestFirst => ordered.ThenBy(i => entries[i].Count).ThenBy(i => entries[i].Name, names).ThenBy(i => entries[i].Quality),
            _ => ordered.ThenBy(i => entries[i].Name, names).ThenBy(i => entries[i].Quality),
        };
        return ordered.ThenBy(i => i).ToList();
    }

    /// <summary>
    /// Lays arranged entries into grid lines <paramref name="columns"/> wide. When grouping is on, each group gets a
    /// heading line and starts on a fresh line; otherwise entries fill lines in order.
    /// </summary>
    public static IReadOnlyList<TerminalLine> Layout(IReadOnlyList<TerminalEntry> entries, TerminalViewOptions options, int columns)
    {
        if (columns < 1)
            throw new ArgumentOutOfRangeException(nameof(columns));
        var order = Arrange(entries, options);
        var lines = new List<TerminalLine>();
        if (!options.Grouped)
        {
            for (int i = 0; i < order.Count; i += columns)
                lines.Add(new TerminalLine(null, 0, order.Skip(i).Take(columns).ToList()));
            return lines;
        }

        foreach (var group in order.GroupBy(i => GroupOf(entries[i].Category)))
        {
            var items = group.ToList();
            lines.Add(new TerminalLine(group.Key, items.Count, Array.Empty<int>()));
            for (int i = 0; i < items.Count; i += columns)
                lines.Add(new TerminalLine(null, 0, items.Skip(i).Take(columns).ToList()));
        }
        return lines;
    }

    /// <summary>The groups that have at least one entry, in display order (for the filter button).</summary>
    public static IReadOnlyList<ItemGroup> GroupsPresent(IEnumerable<TerminalEntry> entries) =>
        entries.Select(e => GroupOf(e.Category)).Distinct().OrderBy(g => g).ToList();
}
