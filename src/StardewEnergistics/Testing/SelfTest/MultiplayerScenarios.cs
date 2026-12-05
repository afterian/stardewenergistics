using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Core.Progression;
using StardewEnergistics.Networks;
using StardewEnergistics.Progression;
using StardewEnergistics.Storage;
using StardewEnergistics.Core.Storage;
using StardewValley;
using SObject = StardewValley.Object;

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

    /// <summary>
    /// Terminal crafting for online farmhands, host side: the checkout gets only ingredients of the player's recipes,
    /// crafting uses them up, closing puts the rest back; the autocraft copy shows the stock and plans on it.
    /// </summary>
    public static IEnumerable<object?> Craft(SelfTestContext c)
    {
        const string Wood = "(O)388", Stone = "(O)390", Parsnip = "(O)24";
        c.BuildBasicNetwork();
        c.InsertDisk(c.T(1, 0), c.NewDisk(Ids.IronDisk));
        var storage = c.StorageAt(c.T(3, 0));
        c.Require("network storage found", storage != null);
        storage!.Put(ItemRegistry.Create(Wood, 60));
        storage.Put(ItemRegistry.Create(Stone, 40));
        storage.Put(ItemRegistry.Create(Parsnip, 5));
        bool knewChest = c.Player.craftingRecipes.ContainsKey("Chest");
        if (!knewChest)
            c.Player.craftingRecipes.Add("Chest", 0);
        try
        {
            c.Step("checkout: only my recipes' ingredients leave storage");
            var inv = c.S.CraftNet.FillCheckout(storage, c.Player, "selftest|0|0");
            c.CheckEqual("checkout has the Wood", 60, inv.CountId(Wood));
            c.CheckEqual("no Wood left in storage meanwhile", 0L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Wood));
            c.CheckEqual("Parsnips aren't an ingredient: they stay in storage", 5L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Parsnip));

            c.Step("crafting a Chest uses the checkout; closing puts the rest back");
            var chest = new CraftingRecipe("Chest", false);
            c.Require("Chest recipe can be made from the checkout", chest.doesFarmerHaveIngredientsInInventory(inv));
            chest.consumeIngredients(new List<StardewValley.Inventories.IInventory> { inv });
            c.CheckEqual("the Chest used 50 Wood", 10, inv.CountId(Wood));
            var left = c.S.CraftNet.EmptyCheckoutInto(c.StorageAt(c.T(3, 0))!, c.Player.UniqueMultiplayerID);
            c.CheckEqual("everything fit back", 0, left.Count);
            c.CheckEqual("the rest of the Wood is back in storage", 10L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Wood));
            c.CheckEqual("the Stone is back too", 40L, SelfTestContext.Stored(c.StorageAt(c.T(3, 0)), Stone));
            c.CheckEqual("checkout is empty", 0, inv.Count(i => i != null));

            c.Step("closing then opening again quickly keeps the new checkout (no late return)");
            long me = c.Player.UniqueMultiplayerID;
            c.S.CraftNet.CheckoutClosed(me);
            c.Check("closing schedules the return", c.S.CraftNet.ReturnPending(me));
            c.Check("opening again cancels it", c.S.CraftNet.CancelPendingReturn(me));
            c.Check("nothing left to empty the reopened checkout", !c.S.CraftNet.ReturnPending(me));

            c.Step("autocraft copy for a farmhand");
            var n = c.Nets.NetworkAt(c.T(0, 0))!;
            var snap = c.S.CraftNet.SnapshotOf(c.Nets, n);
            var stock = Multiplayer.CraftNet.StockOf(snap);
            c.CheckEqual("copy shows the Stone", 40L, stock.Count(new ItemKey(Stone, 0)));
            c.Check("copy has the jobs and rules fields", snap.Error == null);
        }
        finally
        {
            if (!knewChest)
                c.Player.craftingRecipes.Remove("Chest");
            c.S.CraftNet.EmptyCheckoutInto(c.StorageAt(c.T(3, 0))!, c.Player.UniqueMultiplayerID);
        }
        yield break;
    }

    /// <summary>
    /// An online farmhand's Terminal with items that have their own state (flavoured jam, an enchanted tool…), host
    /// side: the farmhand sees them as rows, stores them through their to-host box and takes them through their
    /// to-player box, flavour and all; what can't be stored goes back to them.
    /// </summary>
    public static IEnumerable<object?> TerminalWhole(SelfTestContext c)
    {
        const string Apple = "(O)613", Blueberry = "(O)258", Jelly = "(O)344";
        c.BuildBasicNetwork();
        var disk = c.NewDisk(Ids.IronDisk);
        c.InsertDisk(c.T(1, 0), disk);
        string diskId = SelfTestContext.DiskIdOf(disk);
        var storage = c.StorageAt(c.T(3, 0));
        c.Require("network storage found", storage != null);
        var team = Game1.player.team;
        string toHost = Multiplayer.TerminalNet.ToHostId(Farmhand), toPlayer = Multiplayer.TerminalNet.ToPlayerId(Farmhand);
        try
        {
            var jellies = ItemRegistry.GetObjectTypeDefinition();
            c.Step("the farmhand sees whole items as rows");
            var apple = jellies.CreateFlavoredJelly(ItemRegistry.Create<SObject>(Apple));
            apple.Stack = 3;
            c.Check("apple jelly stored by the host", storage!.Put(apple) == null);
            var rows = Multiplayer.TerminalNet.RowsOf(c.StorageAt(c.T(3, 0))!);
            var row = rows.FirstOrDefault(r => r.ItemId == Jelly);
            c.Require("jelly row sent to the farmhand", row != null, string.Join(", ", rows.Select(r => r.ItemId)));
            c.CheckEqual("row knows its disk", diskId, row!.DiskId);
            c.CheckEqual("row has the count", 3L, row.Count);

            c.Step("the farmhand stores blueberry jelly through their box");
            Multiplayer.TerminalNet.EnsureBoxes(Farmhand);
            var blue = jellies.CreateFlavoredJelly(ItemRegistry.Create<SObject>(Blueberry));
            blue.Stack = 2;
            team.GetOrCreateGlobalInventory(toHost).Add(blue);
            string? error = c.S.TerminalNet.StoreFromBox(Farmhand, c.StorageAt(c.T(3, 0)));
            c.Check("stored with no complaint", error == null, error ?? "");
            c.CheckEqual("the box is empty", 0, team.GetOrCreateGlobalInventory(toHost).Count(i => i != null));
            c.Check("blueberry jelly is on the disk, flavour kept", DiskStore.WholeItems(diskId)
                .Any(i => i is SObject o && o.QualifiedItemId == Jelly && o.preservedParentSheetIndex.Value == "258" && o.Stack == 2));

            c.Step("the farmhand takes one apple jelly");
            var taken = Multiplayer.TerminalNet.TakeRow(c.StorageAt(c.T(3, 0))!, row, 1);
            c.Check("one apple jelly comes out", taken is SObject t && t.preservedParentSheetIndex.Value == "613" && t.Stack == 1,
                taken == null ? "nothing" : $"{taken.Name} x{taken.Stack}");
            c.CheckEqual("two apple jellies left", 2, DiskStore.WholeItems(diskId).Where(i => i is SObject o && o.preservedParentSheetIndex.Value == "613").Sum(i => i!.Stack));
            c.Check("a stale row takes nothing", Multiplayer.TerminalNet.TakeRow(c.StorageAt(c.T(3, 0))!,
                new Multiplayer.TerminalNet.RowDto { ItemId = Jelly, DiskId = diskId, Index = 99, Count = 1 }, 1) == null);

            c.Step("with nowhere to store it, the item goes back to the farmhand");
            team.GetOrCreateGlobalInventory(toHost).Add(ItemRegistry.Create("(W)0"));
            error = c.S.TerminalNet.StoreFromBox(Farmhand, null);
            c.CheckEqual("the farmhand is told why", "terminal.noNetwork", error);
            c.Check("the sword is in the farmhand's to-player box", team.GetOrCreateGlobalInventory(toPlayer).Any(i => i?.QualifiedItemId == "(W)0"));
        }
        finally
        {
            team.globalInventories.Remove(toHost);
            team.globalInventories.Remove(toPlayer);
        }
        yield break;
    }
}
