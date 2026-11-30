using StardewEnergistics.Core.Storage;
using Xunit;

namespace StardewEnergistics.Tests;

public class TerminalViewTests
{
    // Stardew category numbers.
    private const int Vegetable = -75, Fruit = -79, Artisan = -26, Fish = -4, Building = -16, Tool = -99, BigCraftable = -9;

    private static readonly TerminalEntry[] Stock =
    {
        new("Parsnip", Vegetable, 0, 40),
        new("Wine", Artisan, 0, 3, "Artisan Goods"),
        new("Wood", Building, 0, 500),
        new("Apple", Fruit, 0, 12),
        new("Parsnip", Vegetable, 2, 5),   // gold Parsnip
        new("Sardine", Fish, 0, 7, "Fish"),
        new("Pickaxe", Tool, 0, 1),
        new("Keg", BigCraftable, 0, 3),
    };

    private static string[] Names(IReadOnlyList<int> order) => order.Select(i => Stock[i].Name).ToArray();

    [Fact]
    public void DefaultIsAToZThenQuality()
    {
        var order = TerminalView.Arrange(Stock, TerminalViewOptions.Default);
        Assert.Equal(new[] { "Apple", "Keg", "Parsnip", "Parsnip", "Pickaxe", "Sardine", "Wine", "Wood" }, Names(order));
        Assert.Equal(0, Stock[order[2]].Quality);
        Assert.Equal(2, Stock[order[3]].Quality);
    }

    [Fact]
    public void SortsByNameBackwardsAndByAmount()
    {
        Assert.Equal("Wood", Names(TerminalView.Arrange(Stock, new(TerminalSort.NameZa)))[0]);
        Assert.Equal(new[] { "Wood", "Parsnip", "Apple" }, Names(TerminalView.Arrange(Stock, new(TerminalSort.MostFirst))).Take(3));
        // Ties (Keg 3, Wine 3) fall back to name.
        Assert.Equal(new[] { "Pickaxe", "Keg", "Wine" }, Names(TerminalView.Arrange(Stock, new(TerminalSort.FewestFirst))).Take(3));
    }

    [Fact]
    public void SearchMatchesEveryWordInNameOrCategoryText()
    {
        Assert.Equal(new[] { "Parsnip", "Parsnip" }, Names(TerminalView.Arrange(Stock, new(Search: "PARS"))));
        Assert.Equal(new[] { "Wine" }, Names(TerminalView.Arrange(Stock, new(Search: "artisan"))));
        Assert.Equal(new[] { "Wine" }, Names(TerminalView.Arrange(Stock, new(Search: "  goods   wi "))));
        Assert.Empty(TerminalView.Arrange(Stock, new(Search: "wine fish")));
        Assert.Equal(Stock.Length, TerminalView.Arrange(Stock, new(Search: "   ")).Count);
    }

    [Fact]
    public void FilterKeepsOneItemType()
    {
        Assert.Equal(new[] { "Apple", "Parsnip", "Parsnip" }, Names(TerminalView.Arrange(Stock, new(Filter: ItemGroup.Crops))));
        Assert.Equal(new[] { "Pickaxe" }, Names(TerminalView.Arrange(Stock, new(Filter: ItemGroup.ToolsAndGear))));
        Assert.Empty(TerminalView.Arrange(Stock, new(Filter: ItemGroup.Minerals)));
        Assert.Equal(new[] { "Parsnip" }, Names(TerminalView.Arrange(Stock, new(Filter: ItemGroup.Crops, Search: "nip"))).Distinct());
    }

    [Fact]
    public void GroupingOrdersByTypeThenBySort()
    {
        var order = TerminalView.Arrange(Stock, new(TerminalSort.MostFirst, Grouped: true));
        Assert.Equal(new[] { "Parsnip", "Apple", "Parsnip", "Wine", "Sardine", "Wood", "Pickaxe", "Keg" }, Names(order));
    }

    [Fact]
    public void GroupedLayoutHasAHeadingPerTypeAndStartsEachOnANewLine()
    {
        var lines = TerminalView.Layout(Stock, new(Grouped: true), columns: 2);
        Assert.Equal(ItemGroup.Crops, lines[0].Header);
        Assert.Equal(3, lines[0].HeaderCount);
        Assert.Equal(2, lines[1].Items.Count);   // Apple, Parsnip
        Assert.Single(lines[2].Items);           // gold Parsnip on its own line
        Assert.Equal(ItemGroup.ArtisanGoods, lines[3].Header);
        Assert.Equal(new[] { ItemGroup.Crops, ItemGroup.ArtisanGoods, ItemGroup.Fish, ItemGroup.Resources, ItemGroup.ToolsAndGear, ItemGroup.CraftedAndMachines },
            lines.Where(l => l.IsHeader).Select(l => l.Header!.Value));
        Assert.Equal(Stock.Length, lines.Sum(l => l.Items.Count));
    }

    [Fact]
    public void UngroupedLayoutFillsLines()
    {
        var lines = TerminalView.Layout(Stock, TerminalViewOptions.Default, columns: 3);
        Assert.Equal(new[] { 3, 3, 2 }, lines.Select(l => l.Items.Count));
        Assert.DoesNotContain(lines, l => l.IsHeader);
        Assert.Empty(TerminalView.Layout(Array.Empty<TerminalEntry>(), new(Grouped: true), 12));
    }

    [Theory]
    [InlineData(-75, ItemGroup.Crops)]
    [InlineData(-81, ItemGroup.Forage)]
    [InlineData(-6, ItemGroup.AnimalProducts)]
    [InlineData(-27, ItemGroup.ArtisanGoods)]
    [InlineData(-7, ItemGroup.Cooking)]
    [InlineData(-22, ItemGroup.Fish)]
    [InlineData(-2, ItemGroup.Minerals)]
    [InlineData(-15, ItemGroup.Resources)]
    [InlineData(-74, ItemGroup.SeedsAndFertilizer)]
    [InlineData(-96, ItemGroup.ToolsAndGear)]
    [InlineData(-8, ItemGroup.CraftedAndMachines)]
    [InlineData(0, ItemGroup.Other)]
    public void CategoriesMapToTypes(int category, ItemGroup group) => Assert.Equal(group, TerminalView.GroupOf(category));

    [Fact]
    public void FilterButtonCyclesThroughTypesInStorageAndBackToAll()
    {
        var present = TerminalView.GroupsPresent(Stock);
        var o = TerminalViewOptions.Default;
        var seen = new List<ItemGroup?>();
        for (int i = 0; i <= present.Count; i++)
        {
            o = o.NextFilter(present);
            seen.Add(o.Filter);
        }
        Assert.Equal(present.Cast<ItemGroup?>().Append(null), seen);
        Assert.Equal(ItemGroup.CraftedAndMachines, TerminalViewOptions.Default.NextFilter(present, back: true).Filter);
        // A filter whose items are all gone still steps on cleanly.
        Assert.Equal(ItemGroup.Resources, new TerminalViewOptions(Filter: ItemGroup.Minerals).NextFilter(present).Filter);
    }

    [Fact]
    public void SortButtonCyclesAllSorts()
    {
        var o = TerminalViewOptions.Default;
        for (int i = 0; i < 4; i++)
            o = o.NextSort();
        Assert.Equal(TerminalSort.NameAz, o.Sort);
        Assert.Equal(TerminalSort.NameZa, TerminalViewOptions.Default.NextSort().Sort);
    }

    [Fact]
    public void ChoicesRoundTripWithoutTheSearch()
    {
        var o = new TerminalViewOptions(TerminalSort.MostFirst, ItemGroup.Fish, Grouped: true, Search: "carp");
        Assert.Equal(o with { Search = "" }, TerminalViewOptions.Decode(o.Encode()));
        Assert.Equal(TerminalViewOptions.Default, TerminalViewOptions.Decode(null));
        Assert.Equal(TerminalViewOptions.Default, TerminalViewOptions.Decode("garbage|99|x"));
        Assert.Equal(new TerminalViewOptions(Filter: null, Grouped: true), TerminalViewOptions.Decode("NameAz|All|1"));
    }
}
