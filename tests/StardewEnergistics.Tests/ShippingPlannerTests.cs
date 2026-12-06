using StardewEnergistics.Core.Machines;
using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Tests;

public class ShippingPlannerTests
{
    private const string Jelly = "(O)344", Wine = "(O)348", Parsnip = "(O)24";

    private static LinkSettings Settings(InputRule[] inputs, KeepBackRule[]? keep = null) =>
        new(inputs, keep ?? Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, Configured: true);

    [Fact]
    public void JellyOnTheListShipsEveryFlavour()
    {
        // Blackberry and Apple Jelly are stored as separate whole stacks; the list says just "Jelly".
        var rows = new[] { new ShipRow(Jelly, 0, 7), new ShipRow(Jelly, 0, 3), new ShipRow(Parsnip, 0, 5) };
        var plan = ShippingPlanner.Plan(Settings(new[] { new InputRule(new ItemKey(Jelly)) }), rows);
        Assert.Equal(new long[] { 7, 3, 0 }, plan);
    }

    [Fact]
    public void KeepBackCountsAllFlavoursAndKeepsTheBest()
    {
        var rows = new[] { new ShipRow(Wine, 2, 4), new ShipRow(Wine, 0, 6), new ShipRow(Wine, 4, 2) };
        var plan = ShippingPlanner.Plan(Settings(new[] { new InputRule(new ItemKey(Wine)) }, new[] { new KeepBackRule(new ItemKey(Wine), 5) }), rows);
        Assert.Equal(7, plan.Sum());
        Assert.Equal(new long[] { 1, 6, 0 }, plan); // normal first, then gold; iridium kept
    }

    [Fact]
    public void NotSetUpShipsNothing()
    {
        var rows = new[] { new ShipRow(Jelly, 0, 7) };
        Assert.Equal(new long[] { 0 }, ShippingPlanner.Plan(LinkSettings.New, rows));
    }

    [Fact]
    public void ExactQualityRuleShipsOnlyThatQuality()
    {
        var rows = new[] { new ShipRow(Parsnip, 0, 7), new ShipRow(Parsnip, 2, 3) };
        var plan = ShippingPlanner.Plan(Settings(new[] { new InputRule(new ItemKey(Parsnip, 2), AnyQuality: false) }), rows);
        Assert.Equal(new long[] { 0, 3 }, plan);
    }

    [Fact]
    public void TwoItemsOnTheListBothShip()
    {
        var rows = new[] { new ShipRow(Jelly, 0, 2), new ShipRow(Wine, 0, 9) };
        var plan = ShippingPlanner.Plan(Settings(new[] { new InputRule(new ItemKey(Jelly)), new InputRule(new ItemKey(Wine)) },
            new[] { new KeepBackRule(new ItemKey(Wine), 4) }), rows);
        Assert.Equal(new long[] { 2, 5 }, plan);
    }
}
