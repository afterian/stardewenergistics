using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Content;
using StardewEnergistics.Core.Machines;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Core.Wires;
using StardewEnergistics.Crafting;
using StardewEnergistics.Machines;
using StardewEnergistics.Storage;
using StardewValley;
using StardewValley.Tools;
using SObject = StardewValley.Object;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace StardewEnergistics.Testing.SelfTest;

/// <summary>Focused scenarios for single features (the playthrough covers them too, in passing).</summary>
internal static class FeatureScenarios
{
    private static string O(string id) => "(O)" + id;
    private static string BC(string id) => "(BC)" + id;

    private const string CopperBar = "(O)334", GoldBar = "(O)336", IridiumBar = "(O)337", Quartz = "(O)80", RefinedQuartz = "(O)338", Battery = "(O)787", Parsnip = "(O)24";

    /// <summary>Settings: test mode is off for new players, old config.json files are updated once, and a later choice sticks.</summary>
    public static IEnumerable<object?> Config(SelfTestContext c)
    {
        c.Check("test mode is off in a new config", !new ModConfig().TestMode);
        c.Check("a new config needs no update", !new ModConfig { ConfigVersion = ModConfig.CurrentVersion }.Upgrade());

        var old = new ModConfig { ConfigVersion = 0, TestMode = true, CoalPower = 1 };
        c.Check("a version 0 config is updated", old.Upgrade());
        c.Check("version 0: test mode switched off", !old.TestMode);
        c.CheckEqual("version 0: Coal moved to 20 power (1 to 5, then 4x)", 20, old.CoalPower);

        var v1 = new ModConfig { ConfigVersion = 1, TestMode = true, CoalPower = 3 };
        c.Check("a version 1 config is updated", v1.Upgrade());
        c.Check("version 1: test mode switched off", !v1.TestMode);
        c.CheckEqual("version 1: the player's Coal setting kept", 3, v1.CoalPower);

        var v2 = new ModConfig { ConfigVersion = 2, CoalPower = 5 };
        c.Check("a version 2 config is updated", v2.Upgrade());
        c.CheckEqual("version 2: the old Coal default 5 becomes 20 (4x longer burn)", 20, v2.CoalPower);
        var v2Custom = new ModConfig { ConfigVersion = 2, CoalPower = 8 };
        v2Custom.Upgrade();
        c.CheckEqual("version 2: a custom Coal setting kept", 8, v2Custom.CoalPower);
        c.CheckEqual("a new config gives 20 power per Coal", 20, new ModConfig().CoalPower);

        var chosen = new ModConfig { ConfigVersion = ModConfig.CurrentVersion, TestMode = true };
        c.Check("test mode switched back on after the update stays on", !chosen.Upgrade() && chosen.TestMode);
        c.CheckEqual("the config is at the current version", ModConfig.CurrentVersion, v1.ConfigVersion);
        yield break;
    }

    /// <summary>All three processors from the Processor Press; a bar without its other inputs is refused with the reason.</summary>
    public static IEnumerable<object?> Press(SelfTestContext c)
    {
        var tile = c.T(0, 0);
        c.Require("Processor Press placed", c.Place(BC(Ids.ProcessorPress), tile) != null);
        int stat = (int)c.Player.stats.Get(Ids.StatCopperProcessors);

        c.Hold(CopperBar, 1);
        bool took = c.GameAction(tile);
        c.Check("a Copper Bar without Quartz is refused", c.Loc.objects[tile].heldObject.Value == null, $"game action returned {took}");
        c.Check("the press says what's missing", Game1.hudMessages.Any(m => m.message.Contains(ItemRegistry.GetData(Quartz)!.DisplayName)), c.Messages());
        c.CheckEqual("the bar stays in the hand", 1, c.Carried(CopperBar));

        c.CheckEqual("Copper Processor pressed", 1, c.PressProcessors(tile, "334", 1, maxMinutes: 120));
        c.CheckEqual("pressing counts toward Maru's 5", stat + 1, (int)c.Player.stats.Get(Ids.StatCopperProcessors));
        c.CheckEqual("Gold Processor pressed", 1, c.PressProcessors(tile, "336", 1, maxMinutes: 360));
        c.CheckEqual("Iridium Processor pressed", 1, c.PressProcessors(tile, "337", 1));
        c.CheckEqual("the presses used up their other inputs (one of each processor left)", "1 1 0 0 0",
            $"{c.Carried(O(Ids.CopperProcessor))} {c.Carried(O(Ids.GoldProcessor))} {c.Carried(Quartz)} {c.Carried(RefinedQuartz)} {c.Carried("(O)72")}");
        if (!c.Throwaway)
            c.Player.stats.Set(Ids.StatCopperProcessors, stat); // console run: leave the player's count as it was
        yield break;
    }

    /// <summary>Heavy Cable lays from the hand, the wrench changes its colour and hides it, a pickaxe picks it up as Heavy Cable.</summary>
    public static IEnumerable<object?> HeavyCable(SelfTestContext c)
    {
        var tiles = c.Row(1, 0, 3).ToList();
        c.CheckEqual("4 tiles of Heavy Cable laid", 4, c.LayWire(tiles, Ids.HeavyCable));
        var layer = c.S.Wires.For(c.Loc);
        c.Check("they're Heavy Cable", tiles.All(t => layer.Get(SelfTestContext.P(t))?.Kind == WireKind.Heavy));

        c.StandAt(c.T(0, 2), Game1.up);
        c.Hold(O(Ids.NetworkWrench));
        int color = layer.Get(SelfTestContext.P(tiles[0]))!.Color;
        c.Action(tiles[0]);
        c.Check("the wrench's action button changes the colour", layer.Get(SelfTestContext.P(tiles[0]))!.Color != color);
        c.UseTool(tiles[1]);
        c.Check("a wrench tap hides one tile", layer.Get(SelfTestContext.P(tiles[1]))!.Covered);
        c.UseTool(tiles[1]);
        c.Check("a second tap shows it again", !layer.Get(SelfTestContext.P(tiles[1]))!.Covered);

        c.StandAt(c.T(3, 2), Game1.up);
        c.Hold(new Pickaxe());
        c.UseTool(tiles[3]);
        c.Check("the pickaxe picks the cable up", !layer.Has(SelfTestContext.P(tiles[3])));
        yield return Wait.Ticks(2);
        c.Check("it drops as Heavy Cable", c.Debris().Any(i => i.QualifiedItemId == O(Ids.HeavyCable)), string.Join(", ", c.Debris().Select(i => i.QualifiedItemId)));
    }

    /// <summary>Crafting an Iron Disk from a Copper Disk at the crafting menu keeps the disk's ID and everything on it.</summary>
    public static IEnumerable<object?> DiskUpgrade(SelfTestContext c)
    {
        c.BigBackpack();
        if (!c.Player.craftingRecipes.ContainsKey(Ids.IronDisk))
            c.Player.craftingRecipes.Add(Ids.IronDisk, 0);
        var (_, rack, _, terminal) = c.BuildBasicNetwork();
        var copper = c.NewDisk();
        string id = SelfTestContext.DiskIdOf(copper);
        c.InsertDisk(rack.TileLocation, copper);
        var storage = c.StorageAt(terminal.TileLocation)!;
        storage.Put(ItemRegistry.Create(Parsnip, 30));
        c.CheckEqual("30 Parsnips on the disk", 30L, SelfTestContext.Stored(storage, Parsnip));

        c.StandBeside(rack.TileLocation);
        c.HoldNothing();
        c.Action(rack.TileLocation);
        c.Require("the disk comes out of the rack", c.Carried(O(Ids.CopperDisk)) == 1, c.Messages());

        var iron = c.Craft(Ids.IronDisk);
        c.CloseMenu();
        c.Require("Iron Disk crafted", iron != null);
        c.CheckEqual("the Copper Disk was used", 0, c.Carried(O(Ids.CopperDisk)));
        c.CheckEqual("the Iron Disk took over the disk's ID", id, SelfTestContext.DiskIdOf(iron!));

        var fromBackpack = c.TakeFromBackpack(O(Ids.IronDisk))!;
        c.InsertDisk(rack.TileLocation, fromBackpack);
        storage = c.StorageAt(terminal.TileLocation)!;
        c.CheckEqual("the Parsnips are still on it", 30L, SelfTestContext.Stored(storage, Parsnip));
        yield break;
    }

    /// <summary>A Shipping Link on a Mini-Shipping Bin ships its items from storage into the farm's Shipping Bin in the evening.</summary>
    public static IEnumerable<object?> ShippingLink(SelfTestContext c)
    {
        var (_, rack, _, terminal) = c.BuildBasicNetwork();
        c.InsertDisk(rack.TileLocation, c.NewDisk());
        var storage = c.StorageAt(terminal.TileLocation)!;
        storage.Put(ItemRegistry.Create(Parsnip, 12));

        var bin = c.Place("(BC)248", c.T(4, 0))!;
        c.StandBeside(c.T(4, 0));
        c.Hold(O(Ids.ShippingLink));
        c.Action(c.T(4, 0));
        c.Require("Shipping Link attached", bin.modData.ContainsKey(Ids.Data.ShippingLink));
        MachineLinkService.SetSettings(bin.modData, new LinkSettings(
            new[] { new InputRule(new ItemKey(Parsnip, 0)) }, System.Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, true));

        var shippingBin = Game1.getFarm().getShippingBin(Game1.MasterPlayer);
        int before = shippingBin.CountId(Parsnip);
        Quest.Evening(c);
        c.CheckEqual("12 Parsnips shipped into the farm's Shipping Bin", before + 12, shippingBin.CountId(Parsnip));
        c.CheckEqual("storage gave them up", 0L, SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), Parsnip));
        shippingBin.ReduceId(Parsnip, 12); // not really selling them
        yield break;
    }

    /// <summary>
    /// A Shipping Link on the farm's main Shipping Bin with no wire to a powered network ships from its owner's home
    /// network (here the scratch area stands in for "home"); a farmhand with no network at home ships from the
    /// farmhouse's; wire beside the bin that leads nowhere doesn't stop it; flavoured Jelly and Wine ship whole.
    /// </summary>
    public static IEnumerable<object?> ShippingBinHome(SelfTestContext c)
    {
        var (_, rack, _, terminal) = c.BuildBasicNetwork();
        c.InsertDisk(rack.TileLocation, c.NewDisk());
        c.StorageAt(terminal.TileLocation)!.Put(ItemRegistry.Create(Parsnip, 20));

        var farm = Game1.getFarm();
        var bin = farm.buildings.OfType<StardewValley.Buildings.ShippingBin>().FirstOrDefault();
        c.Require("the farm has its Shipping Bin", bin != null);
        var saved = bin!.modData.Pairs.Where(p => p.Key.StartsWith(Ids.ModDataPrefix)).ToDictionary(p => p.Key, p => p.Value);
        foreach (string key in saved.Keys)
            bin.modData.Remove(key);

        long host = Game1.MasterPlayer.UniqueMultiplayerID;
        const long farmhand = 4242424242L;
        ShippingLinkService.HomeForTest = id => id == host ? c.Scratch : null;
        var shippingBin = farm.getShippingBin(Game1.MasterPlayer);
        int before = shippingBin.CountId(Parsnip);
        try
        {
            // Put the Link on the bin like a player: stand below it and use the Link.
            var binTile = new Microsoft.Xna.Framework.Vector2(bin.tileX.Value, bin.tileY.Value);
            var below = binTile + new Microsoft.Xna.Framework.Vector2(0, bin.tilesHigh.Value);
            foreach (object? s in c.Visit(farm, binTile, below)) yield return s;
            c.StandAt(below, Game1.up);
            c.Hold(O(Ids.ShippingLink));
            c.Action(binTile);
            c.Require("Shipping Link on the main Shipping Bin", bin.modData.ContainsKey(Ids.Data.ShippingLink), c.Messages());
            c.CheckEqual("the Link remembers who put it on", host.ToString(), bin.modData.GetValueOrDefault(Ids.Data.LinkOwner));
            c.Check("the message says no wire is needed", c.Showed(c.T("link.added.bin")), c.Messages());

            // Wire beside the bin that leads to no network.
            var beside = binTile + new Microsoft.Xna.Framework.Vector2(-1, 0);
            if (!farm.objects.ContainsKey(beside) && farm.isTilePassable(beside))
                c.LayWire(new[] { beside });
            foreach (object? s in c.GoHome()) yield return s;

            MachineLinkService.SetSettings(bin.modData, new LinkSettings(
                new[] { new InputRule(new ItemKey(Parsnip, 0)) }, new[] { new KeepBackRule(new ItemKey(Parsnip, 0), 5) }, OutputMode.ToStorage, Schedule.AlwaysOn, true));
            c.S.Networks.Clear();
            c.Check("the Link ships from the home network, not by wire", c.S.Shipping.Sources().Any(src => src.Link == bin.modData && !src.ByWire));
            Quest.Evening(c);
            c.CheckEqual("15 Parsnips shipped from the home network (5 kept back)", before + 15, shippingBin.CountId(Parsnip));
            c.CheckEqual("5 Parsnips left in storage", 5L, SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), Parsnip));

            // A farmhand's Link with no network in their cabin ships from the farmhouse's.
            bin.modData[Ids.Data.LinkOwner] = farmhand.ToString();
            c.StorageAt(terminal.TileLocation)!.Put(ItemRegistry.Create(Parsnip, 10));
            Quest.Evening(c);
            c.CheckEqual("a farmhand's Link ships from the farmhouse's network", before + 25, shippingBin.CountId(Parsnip));

            // Flavoured items are stored whole: "Jelly" and "Wine" on the list ship every flavour, keep-back counts them all.
            bin.modData[Ids.Data.LinkOwner] = host.ToString();
            var objects = ItemRegistry.GetObjectTypeDefinition();
            var blackberryJelly = objects.CreateFlavoredJelly(ItemRegistry.Create<SObject>("(O)410"));
            blackberryJelly.Stack = 6;
            var appleJelly = objects.CreateFlavoredJelly(ItemRegistry.Create<SObject>("(O)613"));
            appleJelly.Stack = 2;
            var blackberryWine = objects.CreateFlavoredWine(ItemRegistry.Create<SObject>("(O)410"));
            blackberryWine.Stack = 4;
            var home = c.StorageAt(terminal.TileLocation)!;
            foreach (var item in new Item[] { blackberryJelly, appleJelly, blackberryWine })
                c.Check($"{item.DisplayName} stored", home.Put(item) == null);
            MachineLinkService.SetSettings(bin.modData, new LinkSettings(
                new[] { new InputRule(new ItemKey("(O)344", 0)), new InputRule(new ItemKey("(O)348", 0)) },
                new[] { new KeepBackRule(new ItemKey("(O)344", 0), 3) }, OutputMode.ToStorage, Schedule.AlwaysOn, true));
            int jellyBefore = shippingBin.CountId("(O)344"), wineBefore = shippingBin.CountId("(O)348");
            Quest.Evening(c);
            c.CheckEqual("5 of 8 flavoured Jellies shipped (3 kept back)", jellyBefore + 5, shippingBin.CountId("(O)344"));
            c.CheckEqual("all 4 Blackberry Wine shipped", wineBefore + 4, shippingBin.CountId("(O)348"));
            c.CheckEqual("3 Jellies left on the disk", 3, c.StorageAt(terminal.TileLocation)!.Rows().Where(r => r.Display.QualifiedItemId == "(O)344").Sum(r => (int)r.Count));
            c.Check("the shipped Jelly keeps its flavour", shippingBin.Any(i => i?.QualifiedItemId == "(O)344" && i.Name.Contains("Blackberry")),
                string.Join(", ", shippingBin.Where(i => i != null).Select(i => i!.Name)));
            shippingBin.ReduceId("(O)344", shippingBin.CountId("(O)344") - jellyBefore);
            shippingBin.ReduceId("(O)348", shippingBin.CountId("(O)348") - wineBefore);

            // Nowhere to ship from: nothing happens.
            ShippingLinkService.HomeForTest = _ => null;
            MachineLinkService.SetSettings(bin.modData, new LinkSettings(
                new[] { new InputRule(new ItemKey(Parsnip, 0)) }, System.Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, true));
            c.StorageAt(terminal.TileLocation)!.Put(ItemRegistry.Create(Parsnip, 10));
            Quest.Evening(c);
            c.CheckEqual("no home network: nothing shipped", before + 25, shippingBin.CountId(Parsnip));
        }
        finally
        {
            ShippingLinkService.HomeForTest = null;
            shippingBin.ReduceId(Parsnip, shippingBin.CountId(Parsnip) - before); // not really selling them
            foreach (string key in bin.modData.Keys.Where(k => k.StartsWith(Ids.ModDataPrefix)).ToList())
                bin.modData.Remove(key);
            foreach (var (key, value) in saved)
                bin.modData[key] = value;
        }
    }

    /// <summary>
    /// A linked Furnace left in a state the game never leaves (finished but never marked ready, marked ready but empty,
    /// or claimed by an autocraft job that no longer exists) is put right by its Machine Link and fed again.
    /// </summary>
    public static IEnumerable<object?> StuckFurnace(SelfTestContext c)
    {
        var (_, rack, _, terminal) = c.BuildBasicNetwork(batteries: 3);
        c.InsertDisk(rack.TileLocation, c.NewDisk());
        var storage = c.StorageAt(terminal.TileLocation)!;
        storage.Put(ItemRegistry.Create("(O)378", 60));
        storage.Put(ItemRegistry.Create("(O)382", 10));

        var tile = c.T(4, 0);
        var furnace = c.Place("(BC)13", tile)!;
        c.StandBeside(tile);
        c.Hold(O(Ids.MachineLink));
        c.Action(tile);
        c.Require("Machine Link on the Furnace", furnace.modData.ContainsKey(Ids.Data.MachineLink));
        MachineLinkService.SetSettings(furnace.modData, new LinkSettings(
            new[] { new InputRule(new ItemKey("(O)378", 0)) }, System.Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, true));
        c.S.Networks.Invalidate(c.Loc);
        c.S.Links.OnTimeChanged();
        c.Require("the Furnace is smelting", furnace.heldObject.Value != null);
        yield return null;

        // 1. Holding a bar whose time ran out, never marked ready.
        furnace.MinutesUntilReady = 0;
        furnace.readyForHarvest.Value = false;
        c.S.Links.OnTimeChanged();
        c.Check("stuck once: left alone (it might be mid-update)", furnace.heldObject.Value != null && !furnace.readyForHarvest.Value);
        c.S.Links.OnTimeChanged();
        c.Check("stuck twice: bar collected and the Furnace fed again", furnace.heldObject.Value != null && furnace.MinutesUntilReady > 0,
            $"held {furnace.heldObject.Value?.Name ?? "nothing"}, minutes {furnace.MinutesUntilReady}, ready {furnace.readyForHarvest.Value}");
        c.CheckEqual("the stuck bar went to storage", 1L, SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), "(O)334"));

        // 2. Marked ready with nothing in it.
        furnace.heldObject.Value = null;
        furnace.readyForHarvest.Value = true;
        c.S.Links.OnTimeChanged();
        c.S.Links.OnTimeChanged();
        c.Check("marked ready but empty: reset and fed again", furnace.heldObject.Value != null && !furnace.readyForHarvest.Value,
            $"held {furnace.heldObject.Value?.Name ?? "nothing"}, ready {furnace.readyForHarvest.Value}");

        // 3. Claimed by an autocraft job that ended: the claim is dropped and the Link takes the Furnace back.
        furnace.modData[Ids.Data.ForJob] = "9999";
        furnace.minutesElapsed(600);
        c.Require("the Furnace finished", furnace.readyForHarvest.Value);
        c.S.Links.OnTimeChanged();
        c.Check("while claimed, the Link leaves it", furnace.readyForHarvest.Value);
        c.S.Crafting.ReleaseStaleClaims();
        c.Check("the claim from the ended job is dropped", !furnace.modData.ContainsKey(Ids.Data.ForJob));
        c.S.Links.OnTimeChanged();
        c.Check("then the Link collects and feeds it again", furnace.heldObject.Value != null && !furnace.readyForHarvest.Value && !furnace.modData.ContainsKey(Ids.Data.ForJob));
        c.CheckEqual("two bars in storage now", 2L, SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), "(O)334"));

        // 4. A farmhand's late "collected" lands after the Link refilled it: empty, still lit and counting down.
        // The game never counts down an empty machine and won't let a hopper load one that counts, so it froze.
        c.Require("the Furnace is smelting again", furnace.heldObject.Value != null && furnace.MinutesUntilReady > 0);
        furnace.heldObject.Value = null;
        c.Check("empty and counting: seen as stuck", MachineDriver.IsStuck(furnace));
        c.Check("the game refuses to load it automatically", !furnace.performObjectDropInAction(ItemRegistry.Create("(O)378", 5), true, Game1.MasterPlayer));
        c.S.Links.OnTimeChanged();
        c.S.Links.OnTimeChanged();
        c.Check("empty and counting: reset and fed again", furnace.heldObject.Value != null && furnace.MinutesUntilReady > 0 && !furnace.readyForHarvest.Value,
            $"held {furnace.heldObject.Value?.Name ?? "nothing"}, minutes {furnace.MinutesUntilReady}");
        furnace.minutesElapsed(10);
        c.Check("and it counts down again", furnace.MinutesUntilReady > 0 && furnace.heldObject.Value != null);

        // 5. Cut off from the clock: no location (time never passes) or left hidden by a cutscene (refuses items).
        furnace.Location = null;
        int left = furnace.MinutesUntilReady;
        furnace.minutesElapsed(10);
        c.Check("with no location its time stands still", furnace.MinutesUntilReady == left);
        c.S.Links.OnTimeChanged();
        c.Check("the Link gives it its location back", ReferenceEquals(furnace.Location, c.Loc));
        furnace.minutesElapsed(10);
        c.Check("and its time passes again", furnace.MinutesUntilReady < left);
        furnace.minutesElapsed(600);
        c.S.Links.OnTimeChanged();
        furnace.isTemporarilyInvisible = true;
        furnace.minutesElapsed(600);
        c.S.Links.OnTimeChanged();
        c.Check("a Furnace hidden by a cutscene is shown and fed again", !furnace.isTemporarilyInvisible && furnace.heldObject.Value != null && !furnace.readyForHarvest.Value);
    }

    /// <summary>
    /// Autocraft runs steps in linked machines besides the Furnace: two Network Wrenches from bars and Quartz press
    /// their Copper Processors in a linked Processor Press, and Beer brews in a linked Keg. With no linked machine of
    /// that kind the plan says what's missing instead of waiting for one.
    /// </summary>
    public static IEnumerable<object?> AutocraftMachines(SelfTestContext c)
    {
        bool learned = !c.Player.craftingRecipes.ContainsKey(Ids.NetworkWrench);
        if (learned)
            c.Player.craftingRecipes.Add(Ids.NetworkWrench, 0);
        try
        {
            var (_, rack, _, terminal) = c.BuildBasicNetwork(batteries: 4);
            c.InsertDisk(rack.TileLocation, c.NewDisk());
            c.Place(BC(Ids.CraftingRack), c.T(4, 0));
            var pressTile = c.T(5, 0);
            var press = c.Place(BC(Ids.ProcessorPress), pressTile)!;
            c.LayWire(new[] { c.T(6, 0) });
            var kegTile = c.T(6, 0);
            var keg = c.Place("(BC)12", kegTile)!;
            c.S.Networks.Invalidate(c.Loc);
            var storage = c.StorageAt(terminal.TileLocation)!;
            storage.Put(ItemRegistry.Create(CopperBar, 6));
            storage.Put(ItemRegistry.Create(Quartz, 2));
            storage.Put(ItemRegistry.Create("(O)262", 1)); // Wheat

            var wrench = new ItemKey(O(Ids.NetworkWrench), 0);
            var beer = new ItemKey("(O)346", 0);
            var n = c.NetworkAt(c.T(0, 0))!;
            var before = c.S.Crafting.Plan(c.Nets, n, wrench, 2);
            c.Check("with no linked press, the plan says Copper Processors are missing",
                !before.CanRun && before.Missing.Any(m => m.Item.QualifiedId == O(Ids.CopperProcessor)),
                string.Join(", ", before.Missing.Select(m => $"{m.Count} {m.Item.QualifiedId}")));
            c.Check("with no linked Keg, Beer can't be planned", !c.S.Crafting.Plan(c.Nets, n, beer, 1).CanRun);

            foreach (var t in new[] { pressTile, kegTile })
            {
                c.StandBeside(t);
                c.Hold(O(Ids.MachineLink));
                c.Action(t);
            }
            c.Require("Machine Links on the press and the Keg", press.modData.ContainsKey(Ids.Data.MachineLink) && keg.modData.ContainsKey(Ids.Data.MachineLink));
            c.S.Networks.Invalidate(c.Loc);
            n = c.NetworkAt(c.T(0, 0))!;

            var plan = c.S.Crafting.Plan(c.Nets, n, wrench, 2);
            c.Check("now 2 Network Wrenches can be planned", plan.CanRun, string.Join(", ", plan.Missing.Select(m => $"{m.Count} {m.Item.QualifiedId}")));
            c.Check("the plan presses Copper Processors first",
                plan.Steps.FirstOrDefault()?.Recipe is { } first && CraftingService.MachineOf(first) == BC(Ids.ProcessorPress) && plan.Steps[0].Times == 2,
                string.Join(" > ", plan.Steps.Select(st => $"{st.Recipe.Id} x{st.Times}")));
            c.Require("wrench job starts", c.S.Crafting.Start(c.Nets, n, wrench, 2) == null);
            c.Require("beer job starts", c.S.Crafting.Start(c.Nets, n, beer, 1) == null);
            yield return null;

            int pressed = 0;
            // One Crafting Rack works one job at a time: the wrenches first, then the Beer.
            for (int i = 0; i < 16 && (SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), O(Ids.NetworkWrench)) < 2
                || SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), "(O)346") < 1); i++)
            {
                c.S.Networks.Clear();
                c.S.Crafting.OnTimeChanged();
                if (press.heldObject.Value != null && !press.readyForHarvest.Value)
                {
                    pressed++;
                    c.Check("the press is claimed by the job", press.modData.ContainsKey(Ids.Data.ForJob));
                    c.S.Links.OnTimeChanged();
                    c.Check("its Machine Link leaves a claimed press alone", press.heldObject.Value != null);
                    press.minutesElapsed(120);
                }
                if (keg.heldObject.Value != null && !keg.readyForHarvest.Value)
                    keg.minutesElapsed(10000);
                yield return null;
            }
            storage = c.StorageAt(terminal.TileLocation)!;
            c.CheckEqual("the press ran twice", 2, pressed);
            c.CheckEqual("2 Network Wrenches made", 2L, SelfTestContext.Stored(storage, O(Ids.NetworkWrench)));
            c.CheckEqual("no Copper Processors left over (both went into wrenches)", 0L, SelfTestContext.Stored(storage, O(Ids.CopperProcessor)));
            c.CheckEqual("Quartz used by the press", 0L, SelfTestContext.Stored(storage, Quartz));
            c.CheckEqual("Copper Bars used: 2 pressed, 4 in the wrenches", 0L, SelfTestContext.Stored(storage, CopperBar));
            c.CheckEqual("Beer brewed in the Keg and stored", 1L, SelfTestContext.Stored(storage, "(O)346"));
            c.CheckEqual("the Wheat was used, not given back", 0L, SelfTestContext.Stored(storage, "(O)262"));
            c.Check("the press and the Keg are free again", !press.modData.ContainsKey(Ids.Data.ForJob) && !keg.modData.ContainsKey(Ids.Data.ForJob));
            var core = c.Nets.ObjectOf(c.NetworkAt(c.T(0, 0))!.Core!);
            c.Check("both jobs finished", CraftingService.JobsOf(core).Jobs.All(j => j.Finished));
        }
        finally
        {
            if (learned)
                c.Player.craftingRecipes.Remove(Ids.NetworkWrench);
        }
    }

    /// <summary>A Power Feed on a Lightning Rod moves the rod's Battery Pack into the network's Power Rack on the clock.</summary>
    public static IEnumerable<object?> PowerFeed(SelfTestContext c)
    {
        var (_, _, power, _) = c.BuildBasicNetwork(batteries: 1);
        var rod = c.Place("(BC)9", c.T(4, 0))!;
        c.StandBeside(c.T(4, 0));
        c.Hold(O(Ids.PowerFeed));
        c.Action(c.T(4, 0));
        c.Require("Power Feed attached", rod.modData.ContainsKey(Ids.Data.PowerFeed));

        c.StandBeside(c.T(0, 0));
        c.Hold(O(Ids.PowerFeed));
        c.Action(c.T(0, 0));
        c.Check("a Power Feed on anything else is refused", c.Showed(c.T("feed.notTarget")), c.Messages());

        rod.heldObject.Value = ItemRegistry.Create<SObject>(Battery);
        rod.MinutesUntilReady = 0;
        rod.readyForHarvest.Value = true;
        foreach (object? s in c.TimePasses()) yield return s;
        c.CheckEqual("the rod's Battery Pack went into the Power Rack", 2, RackSlots.GetInts(power, Ids.Data.RackCharge).Count);
        c.Check("the rod is empty", rod.heldObject.Value == null);

        c.StandBeside(c.T(4, 0));
        c.Hold(O(Ids.NetworkWrench));
        c.Action(c.T(4, 0));
        c.Check("the wrench takes the Power Feed off", !rod.modData.ContainsKey(Ids.Data.PowerFeed));
    }

    /// <summary>
    /// A Network Port in the cellar and one in the farmhouse, each on its own wire, join the cellar to the house: a
    /// Terminal in the cellar with no Core of its own sees the house's storage and runs on its power, and a Machine Link
    /// on a Cask there ages flavoured Wine from it. With no power the Port says so. Clicking a Port
    /// says what it joined; with the house's Port gone the cellar is on its own again and its Port says what's missing.
    /// </summary>
    public static IEnumerable<object?> CellarPort(SelfTestContext c)
    {
        var house = Game1.getLocationFromName("FarmHouse") as StardewValley.Locations.FarmHouse;
        c.Require("the farmhouse", house != null);
        var cellar = Networks.NetworkManager.CellarOf(house!) ?? Game1.getLocationFromName("Cellar") as StardewValley.Locations.Cellar;
        c.Require("the farmhouse has a cellar", cellar != null);
        c.CheckEqual("the cellar is the farmhouse's", house!.NameOrUniqueName, Networks.NetworkManager.HouseOfCellar(cellar!)?.NameOrUniqueName);
        string Linked(GameLocation to) => c.Helper.Translation.Get("port.linked", new { building = to.DisplayName });

        var placed = new List<(GameLocation Loc, Microsoft.Xna.Framework.Vector2 Tile)>();
        var wired = new List<(GameLocation Loc, Microsoft.Xna.Framework.Vector2 Tile)>();
        var putBack = new List<System.Action>();
        try
        {
            // A lived-in house may have no room, and its own network and Ports would join in.
            putBack.Add(c.SetAside(house));
            putBack.Add(c.SetAside(cellar!));
            yield return Wait.Ticks(2);

            // Upstairs: Core, Storage Rack with a disk, Power Rack with batteries and a Port, on one row of wire.
            var up = c.FindFreeRow(house, 5);
            c.Require("free floor in the farmhouse for a network", up != null);
            foreach (object? s in c.Visit(house, up!.Value, up.Value + new Microsoft.Xna.Framework.Vector2(1, 1))) yield return s;
            c.LayWire(c.Row(0, 0, 4));
            wired.AddRange(c.Row(0, 0, 4).Select(t => ((GameLocation)house, t)));
            foreach (var (id, x) in new[] { (Ids.ComputerCore, 0), (Ids.StorageRack, 1), (Ids.PowerRack, 2), (Ids.NetworkPort, 4) })
            {
                c.Require($"{id} placed in the farmhouse", c.Place(BC(id), c.T(x, 0)) != null);
                placed.Add((house, c.T(x, 0)));
            }
            for (int i = 0; i < 2; i++)
            {
                c.StandBeside(c.T(2, 0));
                c.Hold(Battery);
                c.Action(c.T(2, 0));
            }
            c.InsertDisk(c.T(1, 0), c.NewDisk());
            c.S.Networks.Clear();
            var houseNet = c.NetworkAt(c.T(0, 0));
            c.Require("the farmhouse network is powered", houseNet != null && c.S.Power.IsPowered(c.Nets, houseNet), houseNet == null ? "no network" : c.S.Power.Describe(c.Nets, houseNet));
            c.Check("12 Parsnips stored upstairs", c.StorageAt(c.T(0, 0))!.Put(ItemRegistry.Create(Parsnip, 12)) == null);
            var housePort = c.T(4, 0);
            c.StandBeside(housePort);
            c.Hold(Parsnip);
            c.Action(housePort);
            c.Check("with no Port in the cellar, the house's Port says to put one there", c.Showed(c.T("port.houseNeedsCellar")), c.Messages());

            // Downstairs: a Port, a Terminal and a Cask on wire, no Core.
            var down = c.FindFreeRow(cellar!, 5);
            c.Require("free floor in the cellar", down != null);
            foreach (object? s in c.Visit(cellar!, down!.Value, down.Value + new Microsoft.Xna.Framework.Vector2(1, 1))) yield return s;
            c.LayWire(c.Row(0, 0, 4));
            wired.AddRange(c.Row(0, 0, 4).Select(t => ((GameLocation)cellar!, t)));
            foreach (var (id, x) in new[] { (Ids.NetworkPort, 0), (Ids.NetworkTerminal, 2), ("163", 4) })
            {
                c.Require($"{id} placed in the cellar", c.Place(BC(id), c.T(x, 0)) != null);
                placed.Add((cellar!, c.T(x, 0)));
            }
            c.S.Networks.Clear();
            var cellarNet = c.NetworkAt(c.T(2, 0));
            c.Require("the cellar's wire is a network", cellarNet != null);
            var group = c.S.Networks.GroupOf(cellarNet!);
            c.Check("the cellar joins the farmhouse network", group != null && group.Members.Contains(houseNet!.Id) && group.Members.Contains(cellarNet!.Id),
                group == null ? "no group" : string.Join(", ", group.Members));
            c.CheckEqual("the farmhouse leads the group", houseNet!.Id, group?.Primary);
            c.Check("the cellar runs on the farmhouse's power", c.S.Power.IsPowered(c.Nets, cellarNet!));
            c.CheckEqual("the cellar's Terminal sees the 12 Parsnips upstairs", 12L, SelfTestContext.Stored(c.StorageAt(c.T(2, 0)), Parsnip));
            var menu = c.OpenTerminal(c.T(2, 0));
            c.Check("the cellar's Terminal opens", menu != null, Game1.activeClickableMenu?.GetType().Name ?? "no menu");
            c.CloseMenu();
            c.StandBeside(c.T(0, 0));
            c.Hold(Parsnip);
            c.Action(c.T(0, 0));
            c.Check("clicking the cellar's Port says it joined the farmhouse", c.Showed(Linked(house)), c.Messages());
            c.Check("and says nothing about power while it has some", !c.Showed(c.T("port.noPower")), c.Messages());

            // A Machine Link on the Cask, set to Wine: it ages flavoured Wine from the house's storage.
            var cask = cellar!.objects[c.T(4, 0)] as StardewValley.Objects.Cask;
            c.Require("the Cask is a Cask", cask != null);
            var wine = ItemRegistry.GetObjectTypeDefinition().CreateFlavoredWine(ItemRegistry.Create<SObject>("(O)410"));
            wine.Stack = 3;
            c.Check("3 Blackberry Wine stored upstairs", c.StorageAt(c.T(2, 0))!.Put(wine) == null);
            c.StandBeside(c.T(4, 0));
            c.Hold(O(Ids.MachineLink));
            c.Check("Machine Link on the Cask", c.Action(c.T(4, 0)) && cask!.modData.ContainsKey(Ids.Data.MachineLink), c.Messages());
            MachineLinkService.SetSettings(cask!.modData, new LinkSettings(
                new[] { new InputRule(new ItemKey("(O)348", 0)) }, new[] { new KeepBackRule(new ItemKey("(O)348", 0), 1) }, OutputMode.ToStorage, Schedule.AlwaysOn, true));
            c.S.Networks.Invalidate(cellar);
            c.S.Links.OnTimeChanged();
            yield return null;
            c.Check("the cellar's Link put flavoured Wine in the Cask", cask.heldObject.Value?.QualifiedItemId == "(O)348" && cask.heldObject.Value.Name.Contains("Blackberry"),
                cask.heldObject.Value?.Name ?? "empty");
            int WineLeft() => c.StorageAt(c.T(2, 0))!.Rows().Where(r => r.Display.QualifiedItemId == "(O)348").Sum(r => (int)r.Count);
            c.CheckEqual("2 Wine left upstairs", 2, WineLeft());

            // No power upstairs: the cellar's Port says so.
            var core = house.objects[up.Value];
            core.modData[Ids.Data.Powered] = "0";
            c.S.Networks.Clear();
            Game1.hudMessages.Clear();
            c.StandBeside(c.T(0, 0));
            c.Hold(Parsnip);
            c.Action(c.T(0, 0));
            c.Check("with no power, the cellar's Port says it's joined but has no power", c.Showed(Linked(house)) && c.Showed(c.T("port.noPower")), c.Messages());
            core.modData[Ids.Data.Powered] = "1";

            // Without the house's Port the cellar is on its own.
            house.objects.Remove(housePort);
            placed.RemoveAll(p => p.Loc == house && p.Tile == housePort);
            c.S.Networks.Clear();
            cellarNet = c.NetworkAt(c.T(2, 0));
            c.Check("with the house's Port gone, the cellar is on its own", cellarNet != null && c.S.Networks.GroupOf(cellarNet) is { Members.Count: 1 });
            c.Check("and isn't powered", cellarNet != null && !c.S.Power.IsPowered(c.Nets, cellarNet));
            Game1.hudMessages.Clear();
            c.StandBeside(c.T(0, 0));
            c.Action(c.T(0, 0));
            c.Check("its Port says to put one in the house", c.Showed(c.T("port.cellarNeedsHouse")), c.Messages());
        }
        finally
        {
            foreach (var (loc, tile) in placed)
                loc.objects.Remove(tile);
            foreach (var (loc, tile) in wired)
                c.S.Wires.For(loc).Remove(SelfTestContext.P(tile));
            foreach (var restore in putBack)
                restore();
            c.S.Networks.Clear();
        }
        foreach (object? s in c.GoHome()) yield return s;
    }

    /// <summary>
    /// Like a player's real cellar: for the farmhouse and every cabin with a cellar, a powered network upstairs with a Port,
    /// and in the cellar a Port wired to one of the Casks the game put there (not a new one), with a Machine Link set to
    /// Wine. The Cask must take Blackberry Wine from upstairs. Logs the Cask's state for diagnosis.
    /// </summary>
    public static IEnumerable<object?> CellarCasks(SelfTestContext c)
    {
        var houses = new List<StardewValley.Locations.FarmHouse>();
        Utility.ForEachLocation(l =>
        {
            if (l is StardewValley.Locations.FarmHouse h && Networks.NetworkManager.CellarOf(h) != null)
                houses.Add(h);
            return true;
        });
        c.Log("houses with a cellar: " + string.Join(", ", houses.Select(h => $"{h.NameOrUniqueName} ({h.GetType().Name}, owner {h.OwnerId}, cellar {h.GetCellarName()})")), StardewModdingAPI.LogLevel.Info);
        c.Require("a house with a cellar", houses.Count > 0);

        foreach (var house in houses)
        {
            var cellar = Networks.NetworkManager.CellarOf(house)!;
            string where = $"{house.NameOrUniqueName} / {cellar.NameOrUniqueName}";
            c.CheckEqual($"{where}: the cellar's house", house.NameOrUniqueName, Networks.NetworkManager.HouseOfCellar(cellar)?.NameOrUniqueName);
            var placed = new List<(GameLocation Loc, Vector2 Tile)>();
            var wired = new List<(GameLocation Loc, Vector2 Tile)>();
            var putBack = new List<System.Action>();
            StardewValley.Objects.Cask? cask = null;
            try
            {
                var casks = cellar.objects.Pairs.Where(p => p.Value is StardewValley.Objects.Cask).Select(p => (Tile: p.Key, Cask: (StardewValley.Objects.Cask)p.Value)).ToList();
                putBack.Add(c.SetAside(house));
                putBack.Add(c.SetAside(cellar));
                foreach (var (tile, k) in casks)
                    cellar.objects[tile] = k;
                c.Log($"{where}: {casks.Count} Casks, {casks.Count(k => k.Cask.heldObject.Value == null)} empty", StardewModdingAPI.LogLevel.Info);
                yield return Wait.Ticks(2);

                // Upstairs: a powered network with a disk and a Port.
                var up = c.FindFreeRow(house, 5);
                c.Require($"{where}: free floor upstairs", up != null);
                foreach (object? s in c.Visit(house, up!.Value, up.Value + new Vector2(1, 1))) yield return s;
                c.LayWire(c.Row(0, 0, 4));
                wired.AddRange(c.Row(0, 0, 4).Select(t => ((GameLocation)house, t)));
                foreach (var (id, x) in new[] { (Ids.ComputerCore, 0), (Ids.StorageRack, 1), (Ids.PowerRack, 2), (Ids.NetworkPort, 4) })
                {
                    c.Require($"{where}: {id} placed upstairs", c.Place(BC(id), c.T(x, 0)) != null);
                    placed.Add((house, c.T(x, 0)));
                }
                for (int i = 0; i < 2; i++)
                {
                    c.StandBeside(c.T(2, 0));
                    c.Hold(Battery);
                    c.Action(c.T(2, 0));
                }
                c.InsertDisk(c.T(1, 0), c.NewDisk());
                c.S.Networks.Clear();
                var houseNet = c.NetworkAt(c.T(0, 0));
                c.Require($"{where}: the house network is powered", houseNet != null && c.S.Power.IsPowered(c.Nets, houseNet));
                var wine = ItemRegistry.GetObjectTypeDefinition().CreateFlavoredWine(ItemRegistry.Create<SObject>("(O)410"));
                wine.Stack = 3;
                c.Check($"{where}: 3 Blackberry Wine stored upstairs", c.StorageAt(c.T(0, 0))!.Put(wine) == null);

                // Downstairs: an empty game-placed Cask with two free tiles to its left (or below it) for wire and a Port.
                Vector2 caskTile = default, portTile = default;
                var wireTiles = new List<Vector2>();
                foreach (var (tile, k) in casks.Where(k => k.Cask.heldObject.Value == null).OrderBy(k => k.Tile.Y).ThenBy(k => k.Tile.X))
                {
                    var l1 = tile + new Vector2(-1, 0);
                    var l2 = tile + new Vector2(-2, 0);
                    var d1 = tile + new Vector2(0, 1);
                    var d2 = tile + new Vector2(-1, 1);
                    if (c.IsFree(cellar, l1) && c.IsFree(cellar, l2)) { caskTile = tile; portTile = l2; wireTiles = new() { l2, l1 }; cask = k; break; }
                    if (c.IsFree(cellar, d1) && c.IsFree(cellar, d2)) { caskTile = tile; portTile = d2; wireTiles = new() { d2, d1 }; cask = k; break; }
                }
                c.Require($"{where}: an empty Cask with room beside it", cask != null);

                // Like a lived-in cellar: some Casks in the group are already aging something.
                int aging = 0;
                foreach (var (tile, k) in casks.Where(k => k.Cask != cask && k.Tile.Y == caskTile.Y && k.Cask.heldObject.Value == null).Take(4))
                {
                    var old = ItemRegistry.GetObjectTypeDefinition().CreateFlavoredWine(ItemRegistry.Create<SObject>("(O)613"));
                    if (k.performObjectDropInAction(old, false, Game1.player))
                        aging++;
                }
                c.Log($"{where}: {aging} other Casks in the row now aging Apple Wine", StardewModdingAPI.LogLevel.Info);
                foreach (object? s in c.Visit(cellar, portTile, portTile + new Vector2(0, 1))) yield return s;
                c.LayWire(wireTiles);
                wired.AddRange(wireTiles.Select(t => ((GameLocation)cellar, t)));
                c.Require($"{where}: Port placed in the cellar", c.Place(BC(Ids.NetworkPort), portTile) != null);
                placed.Add((cellar, portTile));
                c.StandBeside(caskTile);
                c.Hold(O(Ids.MachineLink));
                c.Check($"{where}: Machine Link on the game's Cask at {caskTile}", c.Action(caskTile) && cask!.modData.ContainsKey(Ids.Data.MachineLink), c.Messages());
                MachineLinkService.SetSettings(cask!.modData, new LinkSettings(
                    new[] { new InputRule(new ItemKey("(O)348")) }, System.Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, true));
                c.S.Networks.Clear();

                var nets = c.S.Networks.For(cellar);
                var caskNet = nets.NetworkAt(caskTile);
                var group = caskNet == null ? null : c.S.Networks.GroupOf(caskNet);
                var storage = c.StorageAt(caskTile);
                var row = storage?.Rows().FirstOrDefault(r => r.Key == null && r.Display.QualifiedItemId == "(O)348");
                bool accepts = row != null && storage != null && MachineDriver.AcceptsWhole(cask, row.Display, storage);
                c.Log($"{where}: Cask {caskTile}: held {cask.heldObject.Value?.Name ?? "nothing"}, minutes {cask.MinutesUntilReady}, ready {cask.readyForHarvest.Value}, quality {cask.Quality}, "
                    + $"location {cask.Location?.NameOrUniqueName ?? "none"}, valid cask place {cask.IsValidCaskLocation()}, invisible {cask.isTemporarilyInvisible}; "
                    + $"network {caskNet?.Id ?? "none"}, group [{string.Join(", ", group?.Members ?? new List<string>())}], "
                    + $"powered {(caskNet != null && c.S.Power.IsPowered(nets, caskNet))}, wine rows {storage?.Rows().Count(r => r.Display.QualifiedItemId == "(O)348") ?? -1}, accepts {accepts}",
                    StardewModdingAPI.LogLevel.Info);
                c.Check($"{where}: the Cask's Link is on a powered network joined to the house", caskNet != null && group?.Members.Contains(houseNet!.Id) == true && c.S.Power.IsPowered(nets, caskNet));

                c.S.Links.OnTimeChanged();
                yield return null;
                c.Check($"{where}: the game's Cask took Blackberry Wine", cask.heldObject.Value?.Name?.Contains("Blackberry") == true,
                    $"held {cask.heldObject.Value?.Name ?? "nothing"}, minutes {cask.MinutesUntilReady}, link state {cask.modData.GetValueOrDefault(Ids.Data.LinkState)}, note {cask.modData.GetValueOrDefault(Ids.Data.LinkNote)}");
                c.Check($"{where}: the Link screen's last-run note says how many are working", cask.modData.GetValueOrDefault(Ids.Data.LinkNote)?.Contains("working") == true,
                    cask.modData.GetValueOrDefault(Ids.Data.LinkNote) ?? "no note");
                c.Log($"{where}: note: {cask.modData.GetValueOrDefault(Ids.Data.LinkNote)}", StardewModdingAPI.LogLevel.Info);
            }
            finally
            {
                if (cask != null)
                {
                    foreach (string key in new[] { Ids.Data.MachineLink, Ids.Data.LinkSettings, Ids.Data.LinkState, Ids.Data.LinkNote })
                        cask.modData.Remove(key);
                }
                foreach (var (loc, tile) in placed)
                    loc.objects.Remove(tile);
                foreach (var (loc, tile) in wired)
                    c.S.Wires.For(loc).Remove(SelfTestContext.P(tile));
                foreach (var restore in putBack)
                    restore();
                c.S.Networks.Clear();
            }
        }
        foreach (object? s in c.GoHome()) yield return s;
    }

    /// <summary>The Wireless Terminal opens the network from anywhere in the building; with no network it says so.</summary>
    public static IEnumerable<object?> Wireless(SelfTestContext c)
    {
        c.StandAt(c.T(5, 4), Game1.up);
        c.Hold(O(Ids.WirelessTerminal));
        c.Input.Press(StardewModdingAPI.SButton.MouseRight, c.T(5, 3), c.T(5, 3));
        c.Check("with no network nearby, it says there's none", Game1.activeClickableMenu == null && c.Showed(c.T("wireless.none")), c.Messages());
        c.CloseMenu();

        c.BuildBasicNetwork();
        c.StandAt(c.T(8, 5), Game1.up);
        c.Hold(O(Ids.WirelessTerminal));
        c.Input.Press(StardewModdingAPI.SButton.MouseRight, c.T(8, 4), c.T(8, 4));
        c.Check("the Wireless Terminal opens the Terminal screen", Game1.activeClickableMenu?.GetType().Name == "TerminalMenu", Game1.activeClickableMenu?.GetType().Name ?? "no menu");
        c.CloseMenu();
        yield break;
    }

    /// <summary>
    /// The Terminal's Sort, Show (filter by type) and Group buttons and its search box, clicked like a player:
    /// orders, filters and headings change, taking items still works while grouped, the controller can reach every
    /// button, and the player's choice is kept the next time the Terminal opens.
    /// </summary>
    public static IEnumerable<object?> TerminalView(SelfTestContext c)
    {
        const string Wine = "(O)348", Sardine = "(O)131", Amethyst = "(O)66", Wood = "(O)388", Stone = "(O)390";
        c.BuildBasicNetwork();
        c.InsertDisk(c.T(1, 0), c.NewDisk());
        var term = c.T(3, 0);
        var storage = c.StorageAt(term)!;
        foreach (var (id, n) in new[] { (Parsnip, 30), (Wine, 2), (Sardine, 5), (Amethyst, 1), (Wood, 200), (Stone, 60) })
            c.Check($"stored {n} {id}", storage.Put(ItemRegistry.Create(id, n)) == null);

        var menu = c.OpenTerminal(term) as UI.TerminalMenu;
        c.Require("Terminal opens", menu != null, Game1.activeClickableMenu?.GetType().Name ?? "no menu");
        yield return null;
        string Order() => string.Join(", ", menu!.ShownLayout());
        string First() => menu!.ShownLayout().FirstOrDefault() ?? "";
        string Name(string id) => ItemRegistry.Create(id).DisplayName;

        c.CheckEqual("opens A to Z", Name(Amethyst), First(), Order());

        // Sort: A-Z -> Z-A -> most -> fewest -> A-Z; right-click steps back.
        c.ClickTerminalButton(menu!, "sort");
        c.CheckEqual("Sort: Z to A", Name(Wood), First(), Order());
        c.ClickTerminalButton(menu!, "sort");
        c.CheckEqual("Sort: most first", Name(Wood), First(), Order());
        c.Check("Sort: most first puts Stone second", menu!.ShownLayout().ElementAtOrDefault(1) == Name(Stone), Order());
        c.ClickTerminalButton(menu!, "sort");
        c.CheckEqual("Sort: fewest first", Name(Amethyst), First(), Order());
        c.ClickTerminalButton(menu!, "sort");
        c.CheckEqual("Sort cycles back to A to Z", TerminalSort.NameAz, menu!.View.Sort);
        c.ClickTerminalButton(menu!, "sort", right: true);
        c.CheckEqual("Sort: right-click steps back", TerminalSort.FewestFirst, menu!.View.Sort);
        menu!.View = menu.View with { Sort = TerminalSort.NameAz };

        // Show: steps through the types in storage only.
        var seen = new List<string>();
        for (int i = 0; i < 12 && menu!.View.Filter != ItemGroup.Fish; i++)
        {
            c.ClickTerminalButton(menu, "filter");
            seen.Add(menu.View.Filter?.ToString() ?? "All");
        }
        c.CheckEqual("Show: Fish keeps only the Sardine", Name(Sardine), Order(), string.Join(" > ", seen));
        c.Check("Show skips types with nothing stored", !seen.Contains(nameof(ItemGroup.ToolsAndGear)), string.Join(" > ", seen));
        c.Check("a filtered item can't be clicked", !c.ClickStoredItem(menu!, Wood));
        c.ClickTerminalButton(menu!, "filter", right: true);
        c.CheckEqual("Show: right-click steps back", (ItemGroup?)ItemGroup.ArtisanGoods, menu!.View.Filter);
        menu!.View = menu.View with { Filter = null };

        // Group: a heading per type, crops first, and taking items still works.
        c.ClickTerminalButton(menu!, "group");
        var layout = menu!.ShownLayout().ToList();
        c.CheckEqual("Group: crops heading first", "[Crops]", layout.FirstOrDefault(), Order());
        c.Check("Group: a heading for each type stored", new[] { "[ArtisanGoods]", "[Fish]", "[Minerals]", "[Resources]" }.All(layout.Contains), Order());
        c.Check("Group: Sardine is under Fish", layout.IndexOf("[Fish]") + 1 == layout.IndexOf(Name(Sardine)), Order());
        c.Check("Sardine can be clicked while grouped", c.ClickStoredItem(menu!, Sardine, right: true));
        c.CheckEqual("took one Sardine", 1, c.Carried(Sardine));
        c.CheckEqual("4 Sardines left stored", 4L, SelfTestContext.Stored(c.StorageAt(term), Sardine));
        yield return null;

        // Search: type into the box; matches names and the game's category name; right-click clears.
        var box = c.Helper.Reflection.GetField<StardewValley.Menus.TextBox>(menu!, "search").GetValue();
        c.ClickTerminalButton(menu!, "search");
        Game1.textEntry = null; // on a controller the click opens the on-screen keyboard; type straight into the box instead
        c.Check("clicking the search box selects it", box.Selected);
        foreach (char ch in "wOOd")
            box.RecieveTextInput(ch);
        menu!.update(Game1.currentGameTime);
        c.CheckEqual("search 'wOOd' finds only Wood", $"[Resources], {Name(Wood)}", Order());
        box.Text = "artisan";
        menu.update(Game1.currentGameTime);
        c.CheckEqual("search matches the category name", $"[ArtisanGoods], {Name(Wine)}", Order());
        box.Text = "nothing like this";
        menu.update(Game1.currentGameTime);
        c.Check("no matches shows no items", menu.ShownLayout().Count == 0, Order());
        c.ClickTerminalButton(menu, "search", right: true);
        menu.update(Game1.currentGameTime);
        c.CheckEqual("right-click clears the search", "", box.Text);
        c.Check("everything is back", menu.ShownLayout().Contains(Name(Parsnip)), Order());

        // Controller: every new button is on the snap path.
        string NameOf(int id) => menu.getComponentWithID(id)?.name ?? "none";
        var grid0 = menu.getComponentWithID(5000);
        var sort = menu.allClickableComponents.First(b => b.name == "sort");
        var search = menu.allClickableComponents.First(b => b.name == "search");
        var filter = menu.allClickableComponents.First(b => b.name == "filter");
        c.CheckEqual("controller: up from the grid reaches Sort", "sort", NameOf(grid0.upNeighborID));
        c.CheckEqual("controller: up from Sort reaches the search box", "search", NameOf(sort.upNeighborID));
        c.CheckEqual("controller: right from Sort reaches Show", "filter", NameOf(sort.rightNeighborID));
        c.CheckEqual("controller: right from Show reaches Group", "group", NameOf(filter.rightNeighborID));
        c.CheckEqual("controller: right from search reaches Autocraft", "autocraft", NameOf(search.rightNeighborID));

        // The choice is kept for the next time (opened directly, not through OpenTerminal, which resets it).
        menu.View = new TerminalViewOptions(TerminalSort.MostFirst, ItemGroup.Resources, Grouped: true);
        c.CloseMenu();
        c.StandBeside(term);
        c.HoldNothing();
        c.Action(term);
        var again = Game1.activeClickableMenu as UI.TerminalMenu;
        c.Require("Terminal reopens", again != null);
        c.CheckEqual("reopened with the same sort, filter and grouping", new TerminalViewOptions(TerminalSort.MostFirst, ItemGroup.Resources, Grouped: true), again!.View);
        c.CheckEqual("reopened view: Resources, most first", $"[Resources], {Name(Wood)}, {Name(Stone)}", string.Join(", ", again.ShownLayout()));
        again.View = TerminalViewOptions.Default;
        c.CloseMenu();
    }

    /// <summary>The Advanced Crafting Rack's keep-in-stock rule starts a job overnight and tops the item up on the clock.</summary>
    public static IEnumerable<object?> KeepInStock(SelfTestContext c)
    {
        var (core, rack, _, terminal) = c.BuildBasicNetwork(batteries: 3);
        c.InsertDisk(rack.TileLocation, c.NewDisk());
        c.Place(BC(Ids.AdvancedCraftingRack), c.T(4, 0));
        c.S.Networks.Invalidate(c.Loc);
        var storage = c.StorageAt(terminal.TileLocation)!;
        storage.Put(ItemRegistry.Create(CopperBar, 5));
        storage.Put(ItemRegistry.Create("(O)771", 5));
        var net = c.NetworkAt(c.T(0, 0))!;

        c.Check("keep-in-stock rule for 30 Copper Wire is set", c.S.Crafting.SetStockRule(c.Nets, net, new ItemKey(O(Ids.CopperWire), 0), 30) == null);
        c.CheckEqual("the rule is saved on the rack", 1, CraftingService.StockRulesOf(c.Nets, net).Count);
        Quest.Evening(c);
        c.Check("overnight, a job starts for the missing wire", CraftingService.JobsOf(core).Jobs.Count > 0);
        for (int i = 0; i < 12 && SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), O(Ids.CopperWire)) < 30; i++)
            foreach (object? s in c.TimePasses()) yield return s;
        c.CheckEqual("30 Copper Wire in stock", 30L, SelfTestContext.Stored(c.StorageAt(terminal.TileLocation), O(Ids.CopperWire)));
    }

    /// <summary>
    /// A chain of Preserves Jars on one Machine Link: every jar fills, a jar that already held finished jam is emptied
    /// into storage (jam is kept whole, with its flavour) and refilled, and a jar placed beside the chain later joins
    /// it without being broken and placed again.
    /// </summary>
    public static IEnumerable<object?> MachineChain(SelfTestContext c)
    {
        const string Jar = "(BC)15", Apple = "(O)613", Jelly = "(O)344";
        c.BuildBasicNetwork();
        c.InsertDisk(c.T(1, 0), c.NewDisk());
        var storage = c.StorageAt(c.T(3, 0))!;
        storage.Put(ItemRegistry.Create(Apple, 10));

        c.Step("a jar that already holds finished jam, then the rest of the chain");
        var full = c.Place(Jar, c.T(5, 0));
        c.Require("jar placed", full != null);
        full!.performObjectDropInAction(ItemRegistry.Create(Apple), false, c.Player);
        full.minutesElapsed(10000);
        c.Require("that jar's jam is ready", full.readyForHarvest.Value && full.heldObject.Value?.QualifiedItemId == Jelly,
            full.heldObject.Value?.QualifiedItemId ?? "empty");
        var first = c.Place(Jar, c.T(4, 0))!;
        var third = c.Place(Jar, c.T(6, 0))!;
        c.Require("chain placed", first != null && third != null);

        c.StandBeside(c.T(4, 0));
        c.Hold(O(Ids.MachineLink));
        c.Check("Machine Link attached to the first jar", c.Action(c.T(4, 0)) && first.modData.ContainsKey(Ids.Data.MachineLink));
        MachineLinkService.SetSettings(first.modData, new LinkSettings(
            new[] { new InputRule(new ItemKey(Apple, 0)) }, System.Array.Empty<KeepBackRule>(), OutputMode.ToStorage, Schedule.AlwaysOn, true));
        c.S.Networks.Invalidate(c.Loc);
        c.S.Links.OnTimeChanged();
        yield return null;

        storage = c.StorageAt(c.T(3, 0))!;
        c.Check("first jar filled", first.heldObject.Value != null && !first.readyForHarvest.Value, first.heldObject.Value?.Name ?? "empty");
        c.Check("third jar filled", third.heldObject.Value != null && !third.readyForHarvest.Value, third.heldObject.Value?.Name ?? "empty");
        c.Check("the full jar's jam went into storage", storage.Rows().Any(r => r.DiskId != null && r.Display.QualifiedItemId == Jelly),
            string.Join(", ", storage.Rows().Select(r => r.Display.QualifiedItemId)));
        c.Check("the full jar refilled", full.heldObject.Value != null && !full.readyForHarvest.Value, full.heldObject.Value?.Name ?? "empty");
        c.CheckEqual("three apples used", 7L, SelfTestContext.Stored(storage, Apple));

        c.Step("a jar placed beside the chain later joins it");
        var late = c.Place(Jar, c.T(6, 1));
        c.Require("late jar placed", late != null);
        c.S.Links.OnTimeChanged();
        c.Check("late jar filled without being placed again", late!.heldObject.Value != null, late.heldObject.Value?.Name ?? "empty");

        c.Step("finished jam from the whole chain goes into storage, flavour kept");
        foreach (var jar in new[] { first, full, third, late })
            jar.minutesElapsed(10000);
        c.S.Links.OnTimeChanged();
        storage = c.StorageAt(c.T(3, 0))!;
        long jam = storage.Rows().Where(r => r.DiskId != null && r.Display.QualifiedItemId == Jelly).Sum(r => r.Count);
        c.CheckEqual("five jams stored", 5L, jam);
        c.Check("stored jam is Apple Jelly", storage.Rows().Any(r => r.Display is SObject o && o.QualifiedItemId == Jelly && o.preservedParentSheetIndex.Value == "613"));
    }
}
