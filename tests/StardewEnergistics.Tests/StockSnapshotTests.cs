using StardewEnergistics.Core.Crafting;
using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Tests;

public class StockSnapshotTests
{
    private static readonly ItemKey Wood = new("(O)388", 0), Stone = new("(O)390", 0);

    [Fact]
    public void SumsRepeatedRowsAndSkipsEmpty()
    {
        var s = new StockSnapshot(new[] { (Wood, 5L), (Wood, 7L), (Stone, 0L) });
        Assert.Equal(12, s.Count(Wood));
        Assert.Equal(0, s.Count(Stone));
        Assert.Single(s.All());
    }

    [Fact]
    public void PlannerWorksOnASnapshot()
    {
        var chest = new ItemKey("(BC)130", 0);
        var book = new RecipeBook(new[] { new RecipeDef("Chest", new[] { new ItemAmount(Wood, 50) }, new ItemAmount(chest, 1), RecipeKind.Craft) });
        var plan = new CraftPlanner().Plan(chest, 1, book, new StockSnapshot(new[] { (Wood, 60L) }));
        Assert.True(plan.CanRun);
        Assert.Contains(plan.FromStock, a => a.Item == Wood && a.Count == 50);
    }
}
