using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewEnergistics.Core.Crafting;
using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Crafting;
using StardewEnergistics.Multiplayer;
using StardewValley;

namespace StardewEnergistics.UI;

/// <summary>
/// The autocraft screen for an online farmhand: plans on a copy of the network's storage that the host sends
/// (refreshed about once a second while the screen is open) and asks the host to start, cancel or set rules.
/// </summary>
internal sealed class RemoteAutocraft
{
    private const int RefreshTicks = 60;

    private readonly CraftNet net;
    private readonly GameLocation location;
    private readonly Vector2 tile;
    private readonly IReadOnlyList<ItemKey> craftable;
    private readonly RecipeBook book;
    private readonly CraftPlanner planner = new();
    private CraftNet.Snapshot snap;
    private StockSnapshot stock;
    private int lastAsked;
    private bool asking;

    public RemoteAutocraft(CraftNet net, CraftingService crafting, GameLocation location, Vector2 tile, CraftNet.Snapshot first)
    {
        this.net = net;
        this.location = location;
        this.tile = tile;
        snap = first;
        stock = CraftNet.StockOf(first);
        book = crafting.Book(first.Advanced).WithMachines(first.Machines ?? new List<string>());
        craftable = book.Outputs.ToList();
        lastAsked = Game1.ticks;
    }

    private void Refresh(bool now = false)
    {
        if (asking || (!now && Game1.ticks - lastAsked < RefreshTicks))
            return;
        asking = true;
        lastAsked = Game1.ticks;
        net.AskSnapshot(location, tile, s =>
        {
            asking = false;
            if (s.Error != null)
                return;
            snap = s;
            stock = CraftNet.StockOf(s);
        });
    }

    private static void ShowIfError(string? error)
    {
        if (error != null)
            Game1.showRedMessage(error);
    }

    public AutocraftBackend Backend() => new(
        Craftable: () => craftable,
        Plan: (key, n) => planner.Plan(key, n, book, stock),
        Start: (key, n) =>
        {
            net.AskStart(location, tile, key, n, error =>
            {
                ShowIfError(error);
                Refresh(now: true);
            });
            return null;
        },
        Jobs: () =>
        {
            Refresh();
            return JobQueueCodec.Decode(snap.Jobs).Jobs;
        },
        Cancel: id =>
        {
            net.AskCancel(location, tile, id, error =>
            {
                ShowIfError(error);
                Refresh(now: true);
            });
            return true;
        },
        Advanced: snap.Advanced,
        StockRules: () => StockRuleCodec.Decode(snap.Rules),
        SetStockRule: (key, n) =>
        {
            snap.Rules = StockRuleCodec.Encode(StockRuleCodec.With(StockRuleCodec.Decode(snap.Rules), key, n)); // show it at once
            net.AskSetStock(location, tile, key, n, error =>
            {
                ShowIfError(error);
                Refresh(now: true);
            });
            return null;
        });
}
