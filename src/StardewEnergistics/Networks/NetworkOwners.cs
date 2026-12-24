using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Core.Graph;
using StardewValley;
using StardewValley.Locations;
using SObject = StardewValley.Object;

namespace StardewEnergistics.Networks;

/// <summary>
/// Who owns a network (see docs/multiplayer-plan.md §3): the farmhouse is the host's, a cabin is its farmhand's,
/// a cellar is its house's owner's, another building is whoever had it built, else whoever placed the network's Computer Core, else the host.
/// Worked out on the fly; never saved.
/// </summary>
internal static class NetworkOwners
{
    public static long Host => Game1.MasterPlayer.UniqueMultiplayerID;

    /// <summary>The owner of a network with this Core in this location.</summary>
    public static long OwnerOf(GameLocation location, SObject? core)
    {
        // FarmHouse covers the host's farmhouse and every cabin (Cabin is a FarmHouse).
        if (location is FarmHouse house)
        {
            long id = house.owner?.UniqueMultiplayerID ?? 0;
            return id != 0 ? id : Host;
        }
        // A cellar is its house's owner's.
        if (location is Cellar && NetworkManager.HouseOfCellar(location) is { } above)
            return OwnerOf(above, null);
        if (location.ParentBuilding is { } building && building.owner.Value != 0)
            return building.owner.Value;
        if (core != null && core.owner.Value != 0)
            return core.owner.Value;
        return Host;
    }

    /// <summary>The owner of one network (its Core, if it has one).</summary>
    public static long OwnerOf(LocationNetworks loc, Network n) =>
        OwnerOf(loc.Location, n.Core != null ? loc.ObjectOf(n.Core) : null);

    /// <summary>Every owner of a network's farm-wide group (just its own owner when it isn't joined).</summary>
    public static HashSet<long> OwnersOfGroup(NetworkManager manager, LocationNetworks loc, Network n) =>
        manager.Members(loc, n).Where(m => m.Net.Working).Select(m => OwnerOf(m.Loc, m.Net)).Append(OwnerOf(loc, n)).ToHashSet();
}
