using StardewEnergistics.Core.Machines;
using StardewEnergistics.Core.Storage;
using Xunit;

namespace StardewEnergistics.Tests;

public class RunSoonTests
{
    [Fact]
    public void ARunIsDueShortlyAfterAChange()
    {
        var soon = new RunSoon(delayTicks: 45, minGapTicks: 120);
        Assert.False(soon.TakeDue(0));
        soon.Request(100);
        Assert.False(soon.TakeDue(144));
        Assert.True(soon.TakeDue(145));
        Assert.False(soon.TakeDue(400)); // once
    }

    [Fact]
    public void ABurstOfPlacementsMakesOneRunAfterTheLast()
    {
        var soon = new RunSoon(45, 120);
        soon.Request(100);
        soon.Request(120);
        soon.Request(140);
        Assert.False(soon.TakeDue(170));
        Assert.True(soon.TakeDue(185));
        Assert.False(soon.Pending);
    }

    [Fact]
    public void RunsAreSpacedOut()
    {
        var soon = new RunSoon(45, 120);
        soon.Request(0);
        Assert.True(soon.TakeDue(45));
        soon.Request(50); // would be due at 95, but the last run was at 45
        Assert.False(soon.TakeDue(100));
        Assert.True(soon.TakeDue(165));
    }

    [Fact]
    public void ARegularPassCoversEarlierRequests()
    {
        var soon = new RunSoon(45, 120);
        soon.Request(0);
        soon.Ran(10);
        Assert.False(soon.TakeDue(1000));
    }

    [Fact]
    public void ClearForgetsEverything()
    {
        var soon = new RunSoon(45, 120);
        soon.Request(0);
        soon.Clear();
        Assert.False(soon.Pending);
        soon.Request(0);
        Assert.True(soon.TakeDue(45));
    }
}

public class HandoffTests
{
    [Fact]
    public void HostStoresOnceTheFarmhandsItemHasSynced()
    {
        Assert.False(Handoff.HostReady(System.Array.Empty<string>(), "(O)344", 10));
        Assert.False(Handoff.HostReady(new[] { "(O)388" }, "(O)344", 10));
        Assert.True(Handoff.HostReady(new[] { "(O)388", "(O)344" }, "(O)344", 10));
    }

    [Fact]
    public void HostAnswersAnywayAfterWaiting()
    {
        Assert.True(Handoff.HostReady(System.Array.Empty<string>(), "(O)344", Handoff.MaxWaitTicks));
    }

    [Fact]
    public void StrayItemsGoBackOnlyWhenNothingWaitsForThem()
    {
        Assert.False(Handoff.ReturnOrphans(anyPending: true, strayFor: Handoff.OrphanTicks * 2));
        Assert.False(Handoff.ReturnOrphans(false, null));
        Assert.False(Handoff.ReturnOrphans(false, Handoff.OrphanTicks - 1));
        Assert.True(Handoff.ReturnOrphans(false, Handoff.OrphanTicks));
    }
}
