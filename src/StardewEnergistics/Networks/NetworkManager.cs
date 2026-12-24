using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewEnergistics.Core.Geometry;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.World;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using SObject = StardewValley.Object;

namespace StardewEnergistics.Networks;

/// <summary>A location's networks plus the game objects behind each block.</summary>
internal sealed class LocationNetworks
{
    public LocationNetworks(NetworkManager manager, GameLocation location, NetworkGraph graph, Dictionary<string, SObject> objects, Dictionary<string, Building> bins)
    {
        Manager = manager;
        Location = location;
        Graph = graph;
        Objects = objects;
        Bins = bins;
    }

    public NetworkManager Manager { get; }

    public GameLocation Location { get; }

    public NetworkGraph Graph { get; }

    /// <summary>Block ID → placed object.</summary>
    public Dictionary<string, SObject> Objects { get; }

    /// <summary>Block ID → main Shipping Bin building with a Shipping Link (one block per wired tile beside it).</summary>
    public Dictionary<string, Building> Bins { get; }

    public SObject ObjectOf(BlockNode b) => Objects[b.Id];

    /// <summary>Main Shipping Bins with a Shipping Link on this network (each once).</summary>
    public IEnumerable<Building> BinsOf(Network n) =>
        n.OfKind(BlockKind.ShippingLink).Where(b => Bins.ContainsKey(b.Id)).Select(b => Bins[b.Id]).Distinct();

    /// <summary>The network of the block on a tile (ignoring blocks of other kinds), or null.</summary>
    public Network? NetworkAt(Vector2 tile) => Graph.NetworkAt(new TilePos((int)tile.X, (int)tile.Y));

    public IEnumerable<SObject> ObjectsOf(Network n, BlockKind kind) =>
        n.OfKind(kind).Where(b => Objects.ContainsKey(b.Id)).OrderBy(b => b.Pos.Y).ThenBy(b => b.Pos.X).Select(ObjectOf);

    /// <summary>True if the network can run: it has its own Core, or a Network Port joins it to one.</summary>
    public bool IsActive(Network n) => n.Working || Manager.GroupOf(n)?.Working == true;
}

/// <summary>
/// Builds and caches each location's network graph. A location is rebuilt when its objects
/// change, its wire changes, or code calls <see cref="Invalidate"/> (e.g. a Chest Link was added).
/// </summary>
internal sealed class NetworkManager
{
    private readonly WireLayerStore wires;
    private readonly NetworkGraphBuilder builder;
    private readonly Dictionary<string, LocationNetworks> cache = new();
    public NetworkManager(WireLayerStore wires, ConnectionRule rule = ConnectionRule.OwnTileOrNeighbours)
    {
        builder = new NetworkGraphBuilder(rule);
        this.wires = wires;
        wires.TileChanged += (key, _) =>
        {
            cache.Remove(key);
            links = null;
        };
    }

    private const string InvalidateType = "NetInvalidate";

    /// <summary>A block's settings changed here or for another player (a Link added, set up or taken off…).</summary>
    public event System.Action? Changed;

    private IModHelper? helper;
    private string modId = "";

    /// <summary>Terminals see every building's network before Network Ports exist (config; default off).</summary>
    public bool ReachAllBeforePorts { get; set; }

    public void Register(IModHelper helper, string modId)
    {
        this.helper = helper;
        this.modId = modId;
        helper.Events.World.ObjectListChanged += (_, e) => InvalidateLocal(e.Location);
        helper.Events.World.BuildingListChanged += (_, _) => Clear(); // Ports and the Shipping Bin may have moved
        helper.Events.GameLoop.SaveLoaded += (_, _) => Clear();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Clear();

        // Block settings live in modData, which syncs between players without any event. Rebuild before each
        // 10-minute tick (this handler is added before the services' own TimeChanged handlers), and tell other
        // players when a block changes here so their Terminals and overlays update at once.
        helper.Events.GameLoop.TimeChanged += (_, _) => Clear();
        helper.Events.Multiplayer.ModMessageReceived += (_, e) =>
        {
            if (e.FromModID != modId || e.Type != InvalidateType)
                return;
            string key = e.ReadAs<string>();
            cache.Remove(key);
            links = null;
            pendingRecheck[key] = Game1.ticks + RecheckTicks; // the modData change may arrive just after this message
            Changed?.Invoke();
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
        {
            if (pendingRecheck.Count == 0)
                return;
            foreach (var (key, due) in pendingRecheck.ToList())
            {
                if (Game1.ticks < due)
                    continue;
                pendingRecheck.Remove(key);
                cache.Remove(key);
                links = null;
            }
        };
    }

    private const int RecheckTicks = 30;
    private readonly Dictionary<string, int> pendingRecheck = new();

    public void Clear()
    {
        cache.Clear();
        links = null;
    }

    /// <summary>Rebuild a location's networks after a block's modData changed (e.g. a Chest Link was added), here and for other players.</summary>
    public void Invalidate(GameLocation location)
    {
        InvalidateLocal(location);
        Changed?.Invoke();
        if (helper == null || !Context.IsMultiplayer)
            return;
        long[] peers = helper.Multiplayer.GetConnectedPlayers()
            .Where(p => !p.IsSplitScreen && p.GetMod(modId) != null)
            .Select(p => p.PlayerID)
            .ToArray();
        if (peers.Length > 0)
            helper.Multiplayer.SendMessage(WireLayerStore.KeyOf(location), InvalidateType, new[] { modId }, peers);
    }

    private void InvalidateLocal(GameLocation location)
    {
        cache.Remove(WireLayerStore.KeyOf(location));
        links = null;
    }

    public LocationNetworks For(GameLocation location)
    {
        string key = WireLayerStore.KeyOf(location);
        if (cache.TryGetValue(key, out var cached))
            return cached;

        var layer = wires.For(location);

        var blocks = new List<BlockNode>();
        var objects = new Dictionary<string, SObject>();
        foreach (var (tile, obj) in location.objects.Pairs)
        {
            if (BlockIds.KindOf(obj) is not { } kind)
                continue;
            string id = $"{key}@{(int)tile.X},{(int)tile.Y}";
            blocks.Add(new BlockNode(id, kind, new TilePos((int)tile.X, (int)tile.Y)));
            objects[id] = obj;
        }

        // A Shipping Link on the main Shipping Bin joins through wire on any tile right beside the bin.
        var bins = new Dictionary<string, Building>();
        foreach (var building in location.buildings)
        {
            if (building is not ShippingBin || !building.modData.ContainsKey(Ids.Data.ShippingLink))
                continue;
            foreach (var p in TilesBeside(building))
            {
                if (layer.Get(p) == null)
                    continue;
                string id = $"{key}@bin{building.tileX.Value},{building.tileY.Value}:{p.X},{p.Y}";
                blocks.Add(new BlockNode(id, BlockKind.ShippingLink, p));
                bins[id] = building;
            }
        }

        var result = new LocationNetworks(this, location, builder.Build(layer, blocks), objects, bins);
        cache[key] = result;
        return result;
    }

    /// <summary>Every loaded location that has at least one Computer Core.</summary>
    public IEnumerable<LocationNetworks> AllWithCores()
    {
        var list = new List<LocationNetworks>();
        Utility.ForEachLocation(location =>
        {
            if (location.objects.Values.Any(o => o.QualifiedItemId is "(BC)" + Ids.ComputerCore or "(BC)" + Ids.NetworkPort or "(BC)" + Ids.IslandUplink))
                list.Add(For(location));
            return true;
        });
        return list;
    }

    // ---- Network Ports: farm-wide groups ----

    private LinkGroups? links;
    private Dictionary<string, (LocationNetworks Loc, Network Net)> byId = new();

    /// <summary>The farm-wide group a network belongs to.</summary>
    public LinkGroup? GroupOf(Network n) => Links().GroupOf(n.Id);

    /// <summary>Every network joined with this one (including itself), with its location.</summary>
    public IEnumerable<(LocationNetworks Loc, Network Net)> Members(LocationNetworks loc, Network n)
    {
        var group = GroupOf(n);
        if (group == null || group.Members.Count <= 1)
        {
            yield return (loc, n);
            yield break;
        }
        foreach (string id in group.Members)
            if (byId.TryGetValue(id, out var m))
                yield return m;
    }

    /// <summary>
    /// The network that holds this one's Core-side state (power, autocraft jobs): itself if it has a Core,
    /// else its group's primary network. Null if neither.
    /// </summary>
    public (LocationNetworks Loc, Network Net)? Home(LocationNetworks loc, Network n)
    {
        if (n.Working)
            return (loc, n);
        string? primary = GroupOf(n)?.Primary;
        return primary != null && byId.TryGetValue(primary, out var home) ? home : null;
    }

    /// <summary>The tiles directly beside a building's footprint (not the corners).</summary>
    public static IEnumerable<TilePos> TilesBeside(Building b)
    {
        int bx = b.tileX.Value, by = b.tileY.Value, w = b.tilesWide.Value, h = b.tilesHigh.Value;
        for (int x = bx; x < bx + w; x++)
        {
            yield return new TilePos(x, by - 1);
            yield return new TilePos(x, by + h);
        }
        for (int y = by; y < by + h; y++)
        {
            yield return new TilePos(bx - 1, y);
            yield return new TilePos(bx + w, y);
        }
    }

    /// <summary>The building a Network Port at this farm tile sits beside, if any.</summary>
    public static Building? BuildingBeside(GameLocation outdoors, Vector2 tile)
    {
        int x = (int)tile.X, y = (int)tile.Y;
        foreach (var b in outdoors.buildings)
        {
            int bx = b.tileX.Value, by = b.tileY.Value, w = b.tilesWide.Value, h = b.tilesHigh.Value;
            bool inside = x >= bx && x < bx + w && y >= by && y < by + h;
            bool besideX = (x == bx - 1 || x == bx + w) && y >= by && y < by + h;
            bool besideY = (y == by - 1 || y == by + h) && x >= bx && x < bx + w;
            if (!inside && (besideX || besideY) && b.GetIndoors() != null)
                return b;
        }
        return null;
    }

    /// <summary>The networks here with a Network Port on them.</summary>
    private static IEnumerable<string> PortNetworks(LocationNetworks l) =>
        l.Graph.Networks.Where(n => n.OfKind(BlockKind.Port).Any()).Select(n => n.Id);

    /// <summary>The farmhouse or cabin whose cellar this is (the farmhouse for the first cellar when nobody claims it), or null.</summary>
    public static FarmHouse? HouseOfCellar(GameLocation cellar)
    {
        if (cellar is not Cellar)
            return null;
        FarmHouse? found = null;
        Utility.ForEachLocation(location =>
        {
            if (location is FarmHouse house && house.GetCellarName() == cellar.Name)
            {
                found = house;
                return false;
            }
            return true;
        });
        // Like the game's own cellar stairs: a cellar no cabin claims leads to the farmhouse.
        return found ?? (cellar.Name == "Cellar" ? Game1.getLocationFromName("FarmHouse") as FarmHouse : null);
    }

    /// <summary>The cellar under a farmhouse or cabin, if it has one.</summary>
    public static Cellar? CellarOf(GameLocation location) =>
        location is FarmHouse house && house.GetCellarName() is { } name ? Game1.getLocationFromName(name) as Cellar : null;

    private LinkGroups Links()
    {
        if (links != null)
            return links;

        var nodes = new Dictionary<string, LinkNode>();
        var edges = new List<(string, string)>();
        var ports = new List<PortLink>();
        byId = new Dictionary<string, (LocationNetworks, Network)>();

        void AddLocation(LocationNetworks l)
        {
            // The host's farmhouse leads its group; a farmhand's cabin leads a group without it.
            bool cabin = l.Location is Cabin;
            bool home = !cabin && l.Location is FarmHouse;
            foreach (var n in l.Graph.Networks)
            {
                nodes[n.Id] = new LinkNode(n.Id, n.Working, home, cabin);
                byId[n.Id] = (l, n);
            }
        }

        var locations = AllWithCores();
        foreach (var l in locations)
            AddLocation(l);

        foreach (var l in locations)
        {
            if (!l.Location.IsOutdoors)
                continue;
            foreach (var n in l.Graph.Networks)
            {
                foreach (var port in n.OfKind(BlockKind.Port))
                {
                    var building = BuildingBeside(l.Location, new Vector2(port.Pos.X, port.Pos.Y));
                    var indoors = building?.GetIndoors();
                    if (indoors == null)
                        continue;
                    var inside = For(indoors);
                    if (!byId.ContainsKey(inside.Graph.Networks.FirstOrDefault()?.Id ?? ""))
                        AddLocation(inside);
                    var target = inside.Graph.Networks.FirstOrDefault(x => x.Working);
                    if (target != null)
                    {
                        bool shares = !l.ObjectOf(port).modData.ContainsKey(Ids.Data.PortPrivate);
                        ports.Add(new PortLink(n.Id, target.Id, NetworkOwners.OwnerOf(inside, target), shares));
                    }
                }
            }
        }

        // Ports indoors: a Port in a cellar joins the house above it, when the house has a Port on its wire too.
        foreach (var l in locations.Where(l => l.Location is Cellar))
        {
            var cellarPorts = PortNetworks(l).ToList();
            if (cellarPorts.Count == 0 || HouseOfCellar(l.Location) is not { } house)
                continue;
            var h = For(house);
            if (!byId.ContainsKey(h.Graph.Networks.FirstOrDefault()?.Id ?? ""))
                AddLocation(h);
            edges.AddRange(CellarLinks.Edges(PortNetworks(h), cellarPorts));
        }

        // Optional: before Network Ports, every building's network joins its owner's home (farmhouse or cabin).
        if (ReachAllBeforePorts)
        {
            var homes = new Dictionary<long, string>();
            foreach (var l in locations.Where(l => l.Location is FarmHouse))
                if (l.Graph.Networks.FirstOrDefault(x => x.Working) is { } h)
                    homes[NetworkOwners.OwnerOf(l, h)] = h.Id;
            foreach (var l in locations.Where(l => l.Location is not FarmHouse && (l.Location.ParentBuilding != null || l.Location.NameOrUniqueName is "Greenhouse" or "Cellar")))
                foreach (var n in l.Graph.Networks.Where(x => x.Working))
                    if (homes.TryGetValue(NetworkOwners.OwnerOf(l, n), out string? homeId))
                        edges.Add((homeId, n.Id));
        }

        // Island Uplinks: every network with an Uplink joins every other one (Ginger Island ↔ home farm).
        var uplinked = locations.SelectMany(l => l.Graph.Networks.Where(n => n.OfKind(BlockKind.Uplink).Any())).Select(n => n.Id).ToList();
        for (int i = 1; i < uplinked.Count; i++)
            edges.Add((uplinked[0], uplinked[i]));

        links = FarmLinks.Build(nodes.Values, ports, edges, NetworkOwners.Host);
        return links;
    }
}
