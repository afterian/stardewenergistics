using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Content;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Storage;
using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.Inventories;
using SObject = StardewValley.Object;

namespace StardewEnergistics.Machines;

/// <summary>
/// Drives a vanilla (or modded) machine from Data/Machines with no player present: checks what it accepts,
/// loads an input plus any extra consumed items (e.g. Coal for a Furnace) from network storage, and collects output.
/// Extras are offered through <see cref="SObject.autoLoadFrom"/>, the same hook the game's hopper uses.
/// </summary>
internal static class MachineDriver
{
    public static MachineData? DataOf(SObject machine) => machine.GetMachineData();

    public static bool IsMachine(SObject? obj) => obj != null && obj.GetMachineData() != null && obj is not StardewValley.Objects.Chest;

    public static bool IsIdle(SObject machine) => machine.heldObject.Value == null && !machine.readyForHarvest.Value;

    /// <summary>True if the machine has finished output to collect (an incubating egg never counts).</summary>
    public static bool IsReady(SObject machine) =>
        machine.readyForHarvest.Value && machine.heldObject.Value != null && DataOf(machine)?.IsIncubator != true;

    /// <summary>Whether the machine would take this item now (probe; nothing is used).</summary>
    public static bool Accepts(SObject machine, ItemKey key, long available, NetworkStorage storage)
    {
        var item = StardewItemKeys.Create(key, (int)System.Math.Min(999, System.Math.Max(1, available)));
        var extras = ExtrasInventory(machine, key, storage, take: false);
        return WithAutoLoad(extras, () => machine.performObjectDropInAction(item, true, Game1.MasterPlayer));
    }

    /// <summary>Loads up to <paramref name="usable"/> of an item; returns true if the machine started.</summary>
    public static bool Load(SObject machine, ItemKey key, long usable, NetworkStorage storage)
    {
        var item = storage.Take(key, (int)System.Math.Min(999, usable));
        if (item == null)
            return false;

        // The input goes in the same inventory as the extras, as when a hopper loads a machine. When the machine uses a
        // whole stack, the game takes the item out of that inventory but leaves its Stack as it was, so only what is
        // still in the inventory is unused (putting the input back by its Stack duplicated it).
        var offered = ExtrasInventory(machine, key, storage, take: true);
        offered.Add(item);
        bool loaded = WithAutoLoad(offered, () => machine.performObjectDropInAction(item, false, Game1.MasterPlayer));

        // Put back whatever wasn't used.
        foreach (var unused in offered.Where(i => i != null && i.Stack > 0).ToList())
            storage.Put(unused!);
        return loaded;
    }

    /// <summary>Whether the machine would take one of this whole item (flavoured Wine, Jelly…) now (probe; nothing is used).</summary>
    public static bool AcceptsWhole(SObject machine, Item item, NetworkStorage storage)
    {
        var extras = ExtrasInventory(machine, new ItemKey(item.QualifiedItemId), storage, take: false);
        return WithAutoLoad(extras, () => machine.performObjectDropInAction(item.getOne(), true, Game1.MasterPlayer));
    }

    /// <summary>Loads a whole item already taken out of storage; whatever isn't used goes back. True if the machine started.</summary>
    public static bool LoadWhole(SObject machine, Item item, NetworkStorage storage)
    {
        var offered = ExtrasInventory(machine, new ItemKey(item.QualifiedItemId), storage, take: true);
        offered.Add(item);
        bool loaded = WithAutoLoad(offered, () => machine.performObjectDropInAction(item, false, Game1.MasterPlayer));
        foreach (var unused in offered.Where(i => i != null && i.Stack > 0).ToList())
            storage.Put(unused!);
        return loaded;
    }

    /// <summary>
    /// A state the game never leaves on its own, so the machine would sit forever looking busy:
    /// <list type="bullet">
    /// <item>marked ready with nothing in it;</item>
    /// <item>holding output that is past its time but never marked ready;</item>
    /// <item>empty but still counting down (a Keg that doesn't wobble, a Furnace lit without flames). The game only
    /// counts down while a machine holds something, and refuses automatic loading while it counts, so it stays put
    /// until broken. In multiplayer this happens when a farmhand collects a machine that the host's Link has just
    /// collected and refilled: the farmhand's "now empty" arrives after the refill.</item>
    /// </list>
    /// Incubators never count, and a Cask only when it is empty (it ages by days, counting down from 999999 while full).
    /// </summary>
    public static bool IsStuck(SObject machine)
    {
        if (machine is StardewValley.Objects.Cask)
            return machine.heldObject.Value == null && (machine.MinutesUntilReady > 0 || machine.readyForHarvest.Value);
        if (DataOf(machine)?.IsIncubator == true)
            return false;
        if (machine.readyForHarvest.Value && machine.heldObject.Value == null)
            return true;
        if (machine.heldObject.Value == null)
            return machine.MinutesUntilReady > 0;
        return !machine.readyForHarvest.Value && machine.MinutesUntilReady <= 0;
    }

    /// <summary>
    /// Puts a stuck machine (see <see cref="IsStuck"/>) back the way the game would have: finished output is
    /// marked ready to collect, an empty machine is reset to idle. Returns true if anything changed.
    /// </summary>
    public static bool Repair(SObject machine)
    {
        if (!IsStuck(machine))
            return false;
        if (machine.heldObject.Value != null)
        {
            machine.readyForHarvest.Value = true;
            return true;
        }
        machine.readyForHarvest.Value = false;
        machine.MinutesUntilReady = 0;
        machine.showNextIndex.Value = false;
        machine.ResetParentSheetIndex();
        return true;
    }

    /// <summary>
    /// Clears what stops the game from running a machine at all, on the host: an object that lost its location
    /// (its time never passes), or one left hidden by a cutscene in a place the host hasn't walked into since
    /// (it refuses every item). Returns what was fixed, or null.
    /// </summary>
    public static string? Reattach(SObject machine, GameLocation location)
    {
        string? fixedWhat = null;
        if (!ReferenceEquals(machine.Location, location))
        {
            machine.Location = location;
            fixedWhat = "location";
        }
        if (machine.isTemporarilyInvisible)
        {
            machine.isTemporarilyInvisible = false;
            fixedWhat = fixedWhat == null ? "hidden by a cutscene" : fixedWhat + ", hidden by a cutscene";
        }
        return fixedWhat;
    }

    /// <summary>Takes finished output out of the machine and restarts it like a player would. Returns it, or null.</summary>
    public static Item? Collect(SObject machine)
    {
        if (!IsReady(machine))
            return null;
        Recalculate(machine);
        var output = machine.heldObject.Value;
        if (output == null)
            return null;
        Finish(machine, output);
        return output;
    }

    /// <summary>
    /// Collects finished output into storage. Anything that doesn't fit stays in the machine (it isn't
    /// reset), so a full network never loses output. Returns true if everything was stored.
    /// </summary>
    public static bool CollectInto(SObject machine, NetworkStorage storage)
    {
        if (!IsReady(machine))
            return false;
        Recalculate(machine);
        var output = machine.heldObject.Value;
        if (output == null)
            return false;

        var copy = output.getOne();
        copy.Stack = output.Stack;
        var left = storage.Put(copy);
        if (left != null && left.Stack > 0)
        {
            output.Stack = left.Stack; // the stored part is gone; the rest waits in the machine
            return false;
        }
        Finish(machine, output);
        return true;
    }

    /// <summary>Some outputs (e.g. Bee House honey) are worked out again when collected.</summary>
    private static void Recalculate(SObject machine)
    {
        var data = DataOf(machine);
        if (data == null || machine.lastOutputRuleId.Value == null)
            return;
        var rule = data.OutputRules?.FirstOrDefault(r => r.Id == machine.lastOutputRuleId.Value);
        if (rule?.RecalculateOnCollect != true)
            return;
        var previous = machine.heldObject.Value;
        machine.heldObject.Value = null;
        machine.OutputMachine(data, rule, machine.lastInputItem.Value, null, machine.Location, false);
        machine.heldObject.Value ??= previous;
    }

    /// <summary>
    /// Resets the machine after its output was taken, the way the game does when a player collects it:
    /// stats, then the machine's "output collected" rule (Crystalarium, Solar Panel, Mushroom Box… start again), then tappers.
    /// </summary>
    private static void Finish(SObject machine, Item output)
    {
        var data = DataOf(machine);
        MachineDataUtility.UpdateStats(data?.StatsToIncrementWhenHarvested, output, System.Math.Max(1, output.Stack));

        machine.heldObject.Value = null;
        machine.readyForHarvest.Value = false;
        machine.showNextIndex.Value = false;
        machine.ResetParentSheetIndex();

        if (data != null && MachineDataUtility.TryGetMachineOutputRule(machine, data, MachineOutputTrigger.OutputCollected, output.getOne(), null, machine.Location, out MachineOutputRule rule, out _, out _, out _))
            machine.OutputMachine(data, rule, machine.lastInputItem.Value, null, machine.Location, false);

        if (machine.IsTapper() && machine.Location.terrainFeatures.TryGetValue(machine.TileLocation, out var feature) && feature is StardewValley.TerrainFeatures.Tree tree)
            tree.UpdateTapperProduct(machine, output as SObject);
    }

    /// <summary>
    /// The machine's extra consumed items, copied (probe) or taken (load) from storage: the machine's own
    /// extras from Data/Machines (e.g. Coal for a Furnace), plus the Processor Press's per-processor parts.
    /// </summary>
    private static Inventory ExtrasInventory(SObject machine, ItemKey input, NetworkStorage storage, bool take)
    {
        var inv = new Inventory();
        var wanted = new List<(string Id, int Count)>();
        var own = DataOf(machine)?.AdditionalConsumedItems;
        if (own != null)
        {
            foreach (var extra in own)
                wanted.Add((ItemRegistry.QualifyItemId(extra.ItemId) ?? extra.ItemId, extra.RequiredCount));
        }
        if (machine.QualifiedItemId == "(BC)" + Ids.ProcessorPress && ProcessorPressOutput.ExtrasByBar.TryGetValue(input.QualifiedId, out var parts))
            wanted.AddRange(parts);

        foreach (var (id, count) in wanted)
        {
            var key = new ItemKey(id);
            long have = storage.Count(key);
            int n = (int)System.Math.Min(have, count);
            if (n <= 0)
                continue;
            var item = take ? storage.Take(key, n) : StardewItemKeys.Create(key, n);
            if (item != null)
                inv.Add(item);
        }
        return inv;
    }

    private static bool WithAutoLoad(IInventory extras, System.Func<bool> action)
    {
        var old = SObject.autoLoadFrom;
        SObject.autoLoadFrom = extras;
        try
        {
            return action();
        }
        finally
        {
            SObject.autoLoadFrom = old;
        }
    }

    /// <summary>Qualified machine ID on a tile, if it's a machine.</summary>
    public static string? MachineIdAt(GameLocation location, int x, int y) =>
        location.objects.TryGetValue(new Microsoft.Xna.Framework.Vector2(x, y), out var obj) && IsMachine(obj) ? obj.QualifiedItemId : null;
}
