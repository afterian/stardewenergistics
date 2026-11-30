using StardewEnergistics.Core.Graph;

namespace StardewEnergistics.Tests;

public class FarmLinksTests
{
    private const long Host = 1, Ann = 2, Bo = 3;

    private static LinkNode[] Nodes() => new[]
    {
        new LinkNode("house", true, IsHome: true),
        new LinkNode("cabinAnn", true, IsOwnerHome: true),
        new LinkNode("shedAnn", true),
        new LinkNode("cabinBo", true, IsOwnerHome: true),
        new LinkNode("barnHost", true),
        new LinkNode("farm", false),
    };

    private static LinkGroups Build(params PortLink[] ports) => FarmLinks.Build(Nodes(), ports, Array.Empty<(string, string)>(), Host);

    [Fact]
    public void OwnNetworksJoinOnOneCable()
    {
        var g = Build(new PortLink("farm", "house", Host), new PortLink("farm", "barnHost", Host));
        var group = g.GroupOf("house")!;
        Assert.Same(group, g.GroupOf("barnHost"));
        Assert.Same(group, g.GroupOf("farm"));
        Assert.Equal(new[] { "barnHost", "farm", "house" }, group.Members);
        Assert.Equal("house", group.Primary);
    }

    [Fact]
    public void TwoPlayersJoinThroughSharingPorts()
    {
        var g = Build(new PortLink("farm", "house", Host), new PortLink("farm", "cabinAnn", Ann));
        Assert.Same(g.GroupOf("house"), g.GroupOf("cabinAnn"));
        Assert.Equal("house", g.GroupOf("cabinAnn")!.Primary);
    }

    [Fact]
    public void APrivatePortKeepsItsOwnerApart()
    {
        var g = Build(new PortLink("farm", "house", Host), new PortLink("farm", "cabinAnn", Ann, Shares: false), new PortLink("farm", "shedAnn", Ann));
        Assert.NotSame(g.GroupOf("house"), g.GroupOf("cabinAnn"));
        // Ann's own buildings on the cable still join each other.
        Assert.Same(g.GroupOf("cabinAnn"), g.GroupOf("shedAnn"));
        Assert.Equal("cabinAnn", g.GroupOf("shedAnn")!.Primary);
        // The cable goes with the sharing player.
        Assert.Same(g.GroupOf("house"), g.GroupOf("farm"));
    }

    [Fact]
    public void APrivatePortAloneStillJoinsTheCable()
    {
        var g = Build(new PortLink("farm", "cabinAnn", Ann, Shares: false));
        Assert.Same(g.GroupOf("cabinAnn"), g.GroupOf("farm"));
    }

    [Fact]
    public void NobodySharingGivesTheCableToTheHost()
    {
        var g = Build(new PortLink("farm", "barnHost", Host, Shares: false), new PortLink("farm", "cabinBo", Bo, Shares: false));
        Assert.Same(g.GroupOf("barnHost"), g.GroupOf("farm"));
        Assert.NotSame(g.GroupOf("cabinBo"), g.GroupOf("farm"));
    }

    [Fact]
    public void NobodySharingWithoutTheHostGivesTheCableToTheLowestOwner()
    {
        var g = Build(new PortLink("farm", "cabinAnn", Ann, Shares: false), new PortLink("farm", "cabinBo", Bo, Shares: false));
        Assert.Same(g.GroupOf("cabinAnn"), g.GroupOf("farm"));
        Assert.NotSame(g.GroupOf("cabinBo"), g.GroupOf("farm"));
    }

    [Fact]
    public void ACabinLeadsAGroupWithoutTheFarmhouse()
    {
        var g = Build(new PortLink("farm", "cabinBo", Bo), new PortLink("farm", "barnHost", Host));
        Assert.Equal("cabinBo", g.GroupOf("barnHost")!.Primary);
    }

    [Fact]
    public void LanesAreNeverMembers()
    {
        var g = Build(new PortLink("farm", "house", Host), new PortLink("farm", "cabinAnn", Ann));
        Assert.DoesNotContain(g.All.SelectMany(x => x.Members), m => m.Contains("#lane"));
        Assert.Equal(3, g.GroupOf("house")!.Members.Count);
    }

    [Fact]
    public void OtherLinksStillJoin()
    {
        var g = FarmLinks.Build(Nodes(), Array.Empty<PortLink>(), new[] { ("house", "barnHost") }, Host);
        Assert.Same(g.GroupOf("house"), g.GroupOf("barnHost"));
    }
}
