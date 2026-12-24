using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Multiplayer;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewEnergistics.Storage;
using StardewEnergistics.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Menus;
using Network = StardewEnergistics.Core.Graph.Network;

namespace StardewEnergistics.Crafting;

/// <summary>
/// The kitchen cooks from network storage (user, 2026-12-06): when the game's cooking page opens (the stove, or any
/// cooking page), the cooking ingredients in the powered network of that building join the fridge and mini-fridges
/// as ingredient sources. Like the Terminal's crafting page, only ingredients of recipes the player knows leave
/// storage, and what's left goes back when the page closes. The host and split-screen players take them straight
/// from storage; an online farmhand (in their cabin, say) gets them through the host's crafting checkout.
/// </summary>
internal sealed class KitchenService
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;
    private readonly CraftNet craftNet;

    private sealed record Session(CraftingPage Menu, NetworkStorage? Storage, Inventory? Temp, bool Remote);

    private readonly PerScreen<Session?> session = new();

    public KitchenService(IModHelper helper, IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power, CraftNet craftNet)
    {
        this.helper = helper;
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
        this.craftNet = craftNet;
        craftNet.KitchenNetwork = NetworkFor;
    }

    public void Register()
    {
        helper.Events.Display.MenuChanged += OnMenuChanged;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => session.ResetAllScreens();
    }

    private static bool HasLocalState => Context.IsMainPlayer || Context.IsSplitScreen;

    /// <summary>Whether network storage is on this page (this screen).</summary>
    public bool IsAttached(IClickableMenu? menu) => menu != null && session.Value?.Menu == menu;

    /// <summary>Whether a menu is the game's cooking page.</summary>
    public bool IsCookingPage(IClickableMenu? menu) =>
        menu is CraftingPage page && helper.Reflection.GetField<bool>(page, "cooking", required: false)?.GetValue() == true;

    /// <summary>
    /// The network a kitchen in this building cooks from: a working network here (one with its own Core first), or
    /// the network a Network Port joins it to. Null if the building has none.
    /// </summary>
    public (LocationNetworks Loc, Network Net)? NetworkFor(GameLocation location)
    {
        var loc = networks.For(location);
        foreach (var n in loc.Graph.Networks.OrderBy(n => n.Core == null ? 1 : 0))
        {
            if (!loc.IsActive(n))
                continue;
            if (networks.Home(loc, n) is { } home && home.Net.Core != null)
                return home;
        }
        return null;
    }

    private void OnMenuChanged(object? sender, MenuChangedEventArgs e)
    {
        if (session.Value is { } s && e.OldMenu == s.Menu && e.NewMenu != s.Menu)
            Finish();
        if (e.NewMenu is CraftingPage page && session.Value?.Menu != page && IsCookingPage(page) && Game1.currentLocation is { } location)
        {
            try
            {
                Attach(page, location);
            }
            catch (System.Exception ex)
            {
                monitor.Log($"Couldn't add network storage to the cooking page: {ex}", LogLevel.Error);
            }
        }
    }

    /// <summary>
    /// Adds the building's network storage to a cooking page as an ingredient source. Returns true if it did (host
    /// and split-screen) or asked the host to (online farmhand).
    /// </summary>
    public bool Attach(CraftingPage page, GameLocation location)
    {
        Finish();
        if (!HasLocalState)
            return AttachRemote(page, location);

        if (NetworkFor(location) is not { } home)
            return false;
        if (!power.IsPowered(home.Loc, home.Net))
        {
            Game1.showRedMessage(helper.Translation.Get("network.unpowered"));
            return false;
        }
        var storage = NetworkStorage.For(home.Loc, home.Net, disks);
        var temp = new Inventory();
        int stacks = storage.ExtractMatching(temp, RecipeSource.IngredientFilter(Game1.player, monitor, cooking: true), int.MaxValue);
        var materials = Materials(page);
        materials.Add(temp);
        foreach (var chest in storage.Chests)
            if (!materials.Any(m => ReferenceEquals(m, chest.Items)))
                materials.Add(chest.Items);
        session.Value = new Session(page, storage, temp, false);
        monitor.Log($"Kitchen in {location.NameOrUniqueName} cooks from the network: {stacks} stacks, {storage.Chests.Count} linked chests.", LogLevel.Trace);
        return true;
    }

    private bool AttachRemote(CraftingPage page, GameLocation location)
    {
        session.Value = new Session(page, null, null, true);
        craftNet.OpenKitchenCheckout(location, inventory =>
        {
            if (session.Value?.Menu != page || Game1.activeClickableMenu != page)
            {
                // Closed before the host answered: the host puts it all back.
                craftNet.CloseCheckout();
                return;
            }
            Materials(page).Add(inventory);
            monitor.Log($"Kitchen cooks from the host's network: {inventory.Count(i => i != null)} stacks.", LogLevel.Trace);
        }, msg =>
        {
            if (session.Value?.Menu == page)
                session.Value = null;
            if (!string.IsNullOrEmpty(msg))
                Game1.showRedMessage(msg);
        });
        return true;
    }

    /// <summary>The page's ingredient sources (the fridge and mini-fridges), which the page reads and spends from.</summary>
    private List<IInventory> Materials(CraftingPage page)
    {
        var field = helper.Reflection.GetField<List<IInventory>?>(page, "_materialContainers");
        var list = field.GetValue();
        if (list == null)
        {
            list = new List<IInventory>();
            field.SetValue(list);
        }
        return list;
    }

    /// <summary>The cooking page closed: unused ingredients go back to storage (online: the host puts them back).</summary>
    public void Finish()
    {
        var s = session.Value;
        if (s == null)
            return;
        session.Value = null;
        if (s.Remote)
        {
            craftNet.CloseCheckout();
            return;
        }
        var leftovers = s.Storage!.ReturnFromTemp(s.Temp!.ToList());
        foreach (var item in leftovers)
            TerminalItems.Give(item);
        if (leftovers.Count > 0)
            Game1.showRedMessage(helper.Translation.Get("terminal.full"));
        monitor.Log($"Cooking page closed; {leftovers.Count} stacks didn't fit back.", LogLevel.Trace);
    }
}
