using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Core.Progression;
using StardewEnergistics.Networks;
using StardewEnergistics.Progression;
using StardewEnergistics.Storage;
using StardewEnergistics.Core.Storage;
using StardewValley;

namespace StardewEnergistics.Testing.SelfTest;

/// <summary>Multiplayer rules that can be played in one game (docs/multiplayer-plan.md).</summary>
internal static class MultiplayerScenarios
{
    /// <summary>An ID no real player has: stands in for a farmhand who owns a network.</summary>
    private const long Farmhand = 7_000_000_000_000_111;

    private static string Key(long id) => BuiltTiers.KeyFor(Ids.Data.TiersBuilt, id);

    /// <summary>
    /// Each player earns their own tiers: a network's tiers go to its owner only, the farmhouse belongs to the host,
    /// the old farm-wide list is shared out to every player once, and the gates read the player's own list.
    /// </summary>
    public static IEnumerable<object?> Progression(SelfTestContext c)
    {
        var farm = Game1.getFarm();
        long me = c.Player.UniqueMultiplayerID;
        string? myBefore = farm.modData.TryGetValue(Key(me), out string? v) ? v : null;
        string? legacyBefore = farm.modData.TryGetValue(Ids.Data.TiersBuilt, out string? l) ? l : null;
        try
        {
            c.Step("owners: farmhouse is the host's");
            if (Game1.getLocationFromName("FarmHouse") is { } house)
                c.CheckEqual("farmhouse network owner is the host", NetworkOwners.Host, NetworkOwners.OwnerOf(house, null));

            c.Step("a farmhand's network earns the farmhand's tier, not mine");
            ProgressionService.ClearBuilt(c.Player);
            farm.modData.Remove(Key(Farmhand));
            var (core, _, _, _) = c.BuildBasicNetwork();
            core.owner.Value = Farmhand;
            c.S.Networks.Invalidate(c.Loc);
            var n = c.Nets.NetworkAt(c.T(0, 0));
            c.Require("basic network found", n != null);
            c.CheckEqual("network owner follows the Core's placer", Farmhand, NetworkOwners.OwnerOf(c.Nets, n!));
            c.S.Progression.RecordBuilt(c.Nets);
            c.Check("farmhand: storage tier built",
                BuiltTiers.Parse(farm.modData.TryGetValue(Key(Farmhand), out string? fh) ? fh : null).Contains(TierId.T2SimpleStorage));
            c.Check("me: storage tier not built by someone else's network", !ProgressionService.TiersBuilt(c.Player).Contains(TierId.T2SimpleStorage));

            c.Step("my own network earns my tier");
            core.owner.Value = me;
            c.S.Networks.Invalidate(c.Loc);
            c.S.Progression.RecordBuilt(c.Nets);
            c.Check("me: storage tier built", ProgressionService.TiersBuilt(c.Player).Contains(TierId.T2SimpleStorage));
            c.Check("gates read my own list", c.S.Progression.Snapshot(c.Player).TiersBuilt.Contains(TierId.T2SimpleStorage));

            c.Step("an old farm-wide list is shared out to every player once");
            ProgressionService.ClearBuilt(c.Player);
            farm.modData[Ids.Data.TiersBuilt] = "1,2,3";
            c.S.Progression.MigrateFarmWideTiers();
            var mine = ProgressionService.TiersBuilt(c.Player);
            c.Check("me: kept the farm's old tiers", new[] { TierId.T1Components, TierId.T2SimpleStorage, TierId.T3Automation }.All(mine.Contains),
                string.Join(",", mine));
            c.Check("old farm-wide list removed", !farm.modData.ContainsKey(Ids.Data.TiersBuilt));
        }
        finally
        {
            farm.modData.Remove(Key(Farmhand));
            if (myBefore != null)
                farm.modData[Key(me)] = myBefore;
            else
                farm.modData.Remove(Key(me));
            if (legacyBefore != null)
                farm.modData[Ids.Data.TiersBuilt] = legacyBefore;
        }
        yield break;
    }

    /// <summary>
    /// Disks for online farmhands, who only hold a disk's ID: a disk a farmhand crafted bigger gets its new limits on the
    /// host the first time the host reads it at the bigger tier, and the host marks full Storage Racks for farmhands' markers.
    /// </summary>
    public static IEnumerable<object?> Disks(SelfTestContext c)
    {
        c.Step("a disk crafted bigger elsewhere keeps its items and gets the bigger limits");
        var disk = c.NewDisk();
        string id = SelfTestContext.DiskIdOf(disk);
        if (id.Length == 0)
        {
            c.S.Disks.ForItem(disk);
            id = SelfTestContext.DiskIdOf(disk);
        }
        var copper = c.S.Disks.Get(id, DiskTier.Copper);
        long copperMax = copper.Spec.MaxItems;
        c.S.Disks.Get(id, DiskTier.Copper);
        c.CheckEqual("reading at the same tier changes nothing", DiskTier.Copper, c.S.Disks.Get(id, DiskTier.Copper).Tier);
        var iron = c.S.Disks.Get(id, DiskTier.Iron);
        c.CheckEqual("reading at a bigger tier upgrades the disk", DiskTier.Iron, iron.Tier);
        c.Check("bigger tier, bigger limit", iron.Spec.MaxItems > copperMax, $"{copperMax} -> {iron.Spec.MaxItems}");
        c.CheckEqual("reading at a smaller tier never shrinks it", DiskTier.Iron, c.S.Disks.Get(id, DiskTier.Copper).Tier);

        c.Step("the host marks a full Storage Rack for farmhands");
        var (_, rack, _, _) = c.BuildBasicNetwork();
        c.InsertDisk(c.T(1, 0), c.NewDisk());
        var storage = c.StorageAt(c.T(3, 0));
        c.Require("network storage found", storage != null);
        var d = storage!.Disks.Disks[0];
        RackFlags.Update(c.Nets, c.S.Disks);
        c.Check("not full: no mark", !rack.modData.ContainsKey(Ids.Data.RackFull));
        for (int i = 0; i < d.Spec.MaxKinds; i++)
            storage.Put(ItemRegistry.Create(Scenarios.Kinds[i], 1));
        RackFlags.Update(c.Nets, c.S.Disks);
        c.Check("kinds full: rack marked", rack.modData.ContainsKey(Ids.Data.RackFull));
        storage.Take(new ItemKey(Scenarios.Kinds[0], 0), 1);
        RackFlags.Update(c.Nets, c.S.Disks);
        c.Check("room again: mark cleared", !rack.modData.ContainsKey(Ids.Data.RackFull));
        yield break;
    }
}
