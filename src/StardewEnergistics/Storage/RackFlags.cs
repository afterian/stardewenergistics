using System.Linq;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.Networks;
using StardewModdingAPI;
using StardewValley;

namespace StardewEnergistics.Storage;

/// <summary>
/// The host marks each Storage Rack whose network has no room left (<see cref="Ids.Data.RackFull"/> in the rack's
/// modData), so online farmhands, who don't hold disk contents, can show the "full" marker too.
/// </summary>
internal static class RackFlags
{
    /// <summary>True when no disk on the network has room left.</summary>
    public static bool IsFull(LocationNetworks loc, Network network, DiskStore disks)
    {
        var contents = NetworkStorage.ForOne(loc, network, disks).Disks.Disks;
        return contents.Count > 0 && contents.All(d => d.FreeItems <= 0 || (!d.Spec.UnlimitedKinds && d.KindsUsed >= d.Spec.MaxKinds));
    }

    /// <summary>Re-marks every Storage Rack in one location (host).</summary>
    public static void Update(NetworkManager networks, DiskStore disks, string locationName)
    {
        if (!Context.IsMainPlayer)
            return;
        var location = Game1.getLocationFromName(locationName) ?? Game1.getLocationFromName(locationName, true);
        if (location != null)
            Update(networks.For(location), disks);
    }

    /// <summary>Re-marks every Storage Rack on every network (host, each 10 game minutes).</summary>
    public static void UpdateAll(NetworkManager networks, DiskStore disks)
    {
        if (!Context.IsMainPlayer || !Context.IsMultiplayer)
            return;
        foreach (var loc in networks.AllWithCores())
            Update(loc, disks);
    }

    public static void Update(LocationNetworks loc, DiskStore disks)
    {
        foreach (var n in loc.Graph.Networks)
        {
            bool full = n.Working && IsFull(loc, n, disks);
            foreach (var rack in loc.ObjectsOf(n, BlockKind.StorageRack))
            {
                bool marked = rack.modData.ContainsKey(Ids.Data.RackFull);
                if (full && !marked)
                    rack.modData[Ids.Data.RackFull] = "1";
                else if (!full && marked)
                    rack.modData.Remove(Ids.Data.RackFull);
            }
        }
    }
}
