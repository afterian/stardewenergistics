using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.Core.Machines;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewEnergistics.Storage;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Mods;

namespace StardewEnergistics.Machines;

/// <summary>
/// Shipping Links (host, each night): for every item on the Link's list, ship everything above its
/// keep-back amount ("ship all Starfruit Wine above 50") into the farm's shipping bin.
/// A Link on the main Shipping Bin needs no wire: when no powered network reaches it by wire, it ships from the
/// home network (farmhouse or cabin) of the player who put it on, wherever that network is.
/// </summary>
internal sealed class ShippingLinkService
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;

    public ShippingLinkService(IModHelper helper, IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power)
    {
        this.helper = helper;
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
    }

    /// <summary>One Shipping Link and the network it ships from.</summary>
    public sealed record Source(ModDataDictionary Link, LocationNetworks Loc, Network Net, long Owner, bool ByWire);

    /// <summary>The player who put a Link on the main Shipping Bin (the host for Links from before 0.7.2).</summary>
    public static long OwnerOf(ModDataDictionary link) =>
        link.TryGetValue(Ids.Data.LinkOwner, out string? raw) && long.TryParse(raw, out long id) && id != 0 ? id : NetworkOwners.Host;

    /// <summary>Self-test only: stands in for a player's home, so a scenario can use its scratch area as "home".</summary>
    public static System.Func<long, GameLocation?>? HomeForTest { get; set; }

    /// <summary>A player's home (farmhouse for the host, their cabin for a farmhand), or null.</summary>
    public static GameLocation? HomeOf(long player)
    {
        if (HomeForTest != null)
            return HomeForTest(player);
        GameLocation? found = null;
        Utility.ForEachLocation(location =>
        {
            if (location is FarmHouse house && NetworkOwners.OwnerOf(house, null) == player)
            {
                found = house;
                return false;
            }
            return true;
        });
        return found;
    }

    /// <summary>The powered network in a player's home, or null.</summary>
    public (LocationNetworks Loc, Network Net)? HomeNetworkOf(long player)
    {
        if (HomeOf(player) is not { } home)
            return null;
        var loc = networks.For(home);
        var net = loc.Graph.Networks.FirstOrDefault(n => n.Working && power.IsPowered(loc, n));
        return net != null ? (loc, net) : null;
    }

    /// <summary>
    /// The network a wire-less Link on the main Shipping Bin ships from: its owner's home network, else (when that
    /// player has no powered network at home) the farmhouse's. Null if neither has one.
    /// </summary>
    public (LocationNetworks Loc, Network Net)? HomeNetworkFor(long owner) =>
        HomeNetworkOf(owner) ?? (owner != NetworkOwners.Host ? HomeNetworkOf(NetworkOwners.Host) : null);

    /// <summary>
    /// Every Shipping Link that can ship tonight, with the network it ships from: wired Links on powered networks,
    /// then Links on the main Shipping Bin that no powered network reaches by wire, from their owner's home network.
    /// </summary>
    public List<Source> Sources()
    {
        var list = new List<Source>();
        var wiredBins = new HashSet<Building>();
        foreach (var loc in networks.AllWithCores())
        {
            foreach (var n in loc.Graph.Networks.Where(n => loc.IsActive(n) && power.IsPowered(loc, n)))
            {
                foreach (var obj in loc.ObjectsOf(n, BlockKind.ShippingLink))
                    list.Add(new Source(obj.modData, loc, n, NetworkOwners.OwnerOf(loc, n), true));
                foreach (var bin in loc.BinsOf(n))
                {
                    if (wiredBins.Add(bin))
                        list.Add(new Source(bin.modData, loc, n, OwnerOf(bin.modData), true));
                }
            }
        }

        foreach (var bin in Game1.getFarm().buildings.OfType<ShippingBin>())
        {
            if (!bin.modData.ContainsKey(Ids.Data.ShippingLink) || wiredBins.Contains(bin))
                continue;
            long owner = OwnerOf(bin.modData);
            if (HomeNetworkFor(owner) is { } home)
                list.Add(new Source(bin.modData, home.Loc, home.Net, owner, false));
        }
        return list;
    }

    /// <summary>
    /// Takes out of storage everything a Link ships tonight: plain stacks, and whole items such as flavoured Jelly and
    /// Wine (on disks or in linked chests). "Jelly" on the list ships every flavour; keep-back counts them all together.
    /// </summary>
    public static List<Item> TakeToShip(LinkSettings settings, NetworkStorage storage)
    {
        var taken = new List<Item>();
        var ids = settings.Inputs.Select(r => r.Item.QualifiedId).ToHashSet();
        var rows = storage.Rows().Where(r => ids.Contains(r.Key?.QualifiedId ?? r.Display.QualifiedItemId)).ToList();
        var plan = ShippingPlanner.Plan(settings, rows.Select(r => new ShipRow(r.Key?.QualifiedId ?? r.Display.QualifiedItemId, r.Key?.Quality ?? r.Display.Quality, r.Count)).ToList());
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            long left = plan[i];
            while (left > 0)
            {
                int n = (int)System.Math.Min(999, left);
                Item? item = row.Key is { } key ? storage.Take(key, n)
                    : row.DiskId != null ? storage.TakeWhole(row.DiskId, row.Display, n)
                    : row.Chest != null ? storage.TakeFromChest(row.Chest, row.Display, n)
                    : null;
                if (item == null || item.Stack <= 0)
                    break;
                left -= item.Stack;
                taken.Add(item);
            }
        }
        return taken;
    }

    public void OnDayEnding()
    {
        if (!Context.IsMainPlayer)
            return;

        int shipped = 0;
        foreach (var source in Sources())
        {
            var settings = MachineLinkService.SettingsOf(source.Link);
            if (!settings.Configured)
                continue;
            var bin = Game1.getFarm().getShippingBin(Game1.GetPlayer(source.Owner) ?? Game1.MasterPlayer);
            var storage = NetworkStorage.For(source.Loc, source.Net, disks);
            foreach (var item in TakeToShip(settings, storage))
            {
                shipped += item.Stack;
                bin.Add(item);
            }
            source.Link[Ids.Data.LinkState] = "1";
        }

        if (shipped > 0)
        {
            monitor.Log($"Shipping Links shipped {shipped} items.", LogLevel.Debug);
            Game1.addHUDMessage(new HUDMessage(helper.Translation.Get("link.shipped", new { count = shipped })) { noIcon = true });
        }
    }
}
