using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Mods;
using StardewValley.Objects;

namespace StardewEnergistics.Storage;

/// <summary>
/// Runs Pull and Push Chest Links (host): every 10 game minutes, on powered networks, Pull chests empty their
/// listed items (or everything) into network storage, and Push chests are topped up with their listed items from it.
/// Storage chests need nothing here; <see cref="NetworkStorage"/> reads them directly.
/// </summary>
internal sealed class ChestLinkService
{
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;

    public ChestLinkService(IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power)
    {
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
    }

    public static ChestLinkSettings SettingsOf(ModDataDictionary data) =>
        ChestLinkSettingsCodec.Decode(data.TryGetValue(Ids.Data.ChestSettings, out string? json) ? json : null);

    public static void SetSettings(ModDataDictionary data, ChestLinkSettings s)
    {
        if (s.Mode == ChestMode.Storage && s.Filter.Count == 0)
            data.Remove(Ids.Data.ChestSettings);
        else
            data[Ids.Data.ChestSettings] = ChestLinkSettingsCodec.Encode(s);
    }

    /// <summary>Items moved by the last pass (for the self-test and logs).</summary>
    public int LastMoved { get; private set; }

    public void OnTimeChanged()
    {
        if (!Context.IsMainPlayer)
            return;

        int moved = 0;
        foreach (var loc in networks.AllWithCores())
        {
            foreach (var n in loc.Graph.Networks.Where(n => loc.IsActive(n)))
            {
                var chests = loc.ObjectsOf(n, BlockKind.ChestLink).OfType<Chest>()
                    .Select(c => (Chest: c, Settings: SettingsOf(c.modData)))
                    .Where(c => c.Settings.Mode != ChestMode.Storage)
                    .ToList();
                if (chests.Count == 0 || !power.IsPowered(loc, n))
                    continue;

                var storage = NetworkStorage.For(loc, n, disks);
                foreach (var (chest, settings) in chests)
                    moved += settings.Mode == ChestMode.Pull ? Pull(chest, settings, storage) : Push(loc.Location, chest, settings, storage);
            }
        }

        LastMoved = moved;
        if (moved > 0)
            monitor.Log($"Chest Links moved {moved} items.", LogLevel.Trace);
    }

    /// <summary>Moves the chest's allowed items into storage. Whatever doesn't fit stays in the chest.</summary>
    internal static int Pull(Chest chest, ChestLinkSettings settings, NetworkStorage storage)
    {
        int moved = 0;
        for (int i = 0; i < chest.Items.Count; i++)
        {
            var item = chest.Items[i];
            if (item == null || !settings.Allows(item.QualifiedItemId))
                continue;
            int before = item.Stack;
            chest.Items[i] = null;
            var left = storage.Put(item);
            chest.Items[i] = left;
            moved += before - (left?.Stack ?? 0);
        }
        chest.clearNulls();
        return moved;
    }

    /// <summary>Tops the chest up to each listed amount from storage. Stops when the chest is full.</summary>
    internal static int Push(GameLocation location, Chest chest, ChestLinkSettings settings, NetworkStorage storage)
    {
        int moved = 0;
        List<(ItemKey Key, long Count)>? stored = null;
        foreach (var rule in settings.Filter)
        {
            long have = chest.Items.Where(i => i?.QualifiedItemId == rule.QualifiedId).Sum(i => (long)i!.Stack);
            if (have >= rule.Amount)
                continue;
            stored ??= storage.All().ToList();
            foreach (var (key, count) in ChestPush.Plan(rule, have, stored))
            {
                var item = storage.Take(key, count);
                if (item == null)
                    continue;
                int taken = item.Stack;
                var left = chest.addItem(item);
                moved += taken - (left?.Stack ?? 0);
                if (left != null)
                {
                    // Chest full: put the rest back (or drop it beside the chest if storage filled up meanwhile).
                    if (storage.Put(left) is { } spill)
                        Game1.createItemDebris(spill, chest.TileLocation * 64 + new Vector2(32, 32), -1, location);
                    return moved;
                }
            }
            stored = null;
        }
        return moved;
    }
}
