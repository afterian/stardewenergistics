using StardewEnergistics.Core.Graph;
using Xunit;

namespace StardewEnergistics.Tests;

public class CellarLinksTests
{
    [Fact]
    public void CellarPortJoinsTheHousePortAndRunsOnItsPower()
    {
        var nodes = new[] { new LinkNode("house", true, IsHome: true), new LinkNode("cellar", false) };
        var g = new LinkGroups(nodes, CellarLinks.Edges(new[] { "house" }, new[] { "cellar" }));

        var group = g.GroupOf("cellar")!;
        Assert.Same(group, g.GroupOf("house"));
        Assert.True(group.Working);
        Assert.Equal("house", group.Primary);
        Assert.Equal("house", g.PowerSourceOf("cellar", hasCore: false));
    }

    [Fact]
    public void ACellarWithItsOwnCoreKeepsItsPowerButSharesStorage()
    {
        var nodes = new[] { new LinkNode("house", true, IsHome: true), new LinkNode("cellar", true) };
        var g = new LinkGroups(nodes, CellarLinks.Edges(new[] { "house" }, new[] { "cellar" }));

        Assert.Equal(2, g.GroupOf("cellar")!.Members.Count);
        Assert.Equal("house", g.GroupOf("cellar")!.Primary);
        Assert.Equal("cellar", g.PowerSourceOf("cellar", hasCore: true));
    }

    [Fact]
    public void NoPortInTheHouseMeansNoLink()
    {
        Assert.Empty(CellarLinks.Edges(System.Array.Empty<string>(), new[] { "cellar" }));
        Assert.Empty(CellarLinks.Edges(new[] { "house" }, System.Array.Empty<string>()));
    }

    [Fact]
    public void EveryCellarPortNetworkJoinsEveryHousePortNetwork()
    {
        var edges = CellarLinks.Edges(new[] { "h1", "h2", "h1" }, new[] { "c1", "c2" }).ToList();
        Assert.Equal(4, edges.Count);
        Assert.Contains(("h2", "c1"), edges);
    }

    [Fact]
    public void TheCellarJoinsTheRestOfTheFarmThroughTheHouse()
    {
        var nodes = new[] { new LinkNode("house", true, IsHome: true), new LinkNode("cellar", false), new LinkNode("shed", true), new LinkNode("farm", false) };
        var edges = CellarLinks.Edges(new[] { "house" }, new[] { "cellar" }).Concat(new[] { ("house", "farm"), ("shed", "farm") });
        var g = new LinkGroups(nodes, edges);
        Assert.Equal(4, g.GroupOf("shed")!.Members.Count);
        Assert.Contains("cellar", g.GroupOf("shed")!.Members);
    }
}
