using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewEnergistics.Core.Crafting;
using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Crafting;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewEnergistics.Storage;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Inventories;

namespace StardewEnergistics.Multiplayer;

/// <summary>
/// Crafting and autocraft at a Terminal for online farmhands (docs/multiplayer-plan.md §6.2, §6.3). The host stays in
/// charge of storage:
/// <list type="bullet">
/// <item><b>Crafting checkout:</b> the host moves the ingredients of the farmhand's known recipes from storage into a
/// global inventory of that player's (the game syncs it, like a Junimo Chest). The farmhand's crafting page uses it;
/// when the page closes the host puts back what's left. The host also puts it back if the farmhand leaves, before the
/// night's save, and after a load (a crash).</item>
/// <item><b>Autocraft:</b> the farmhand gets a copy of storage, jobs and keep-in-stock rules, plans on the copy, and
/// asks the host to start, cancel or set a rule. The host re-plans on real storage when it starts a job.</item>
/// </list>
/// </summary>
internal sealed class CraftNet
{
    private const string OpenType = "CraftOpen", ReadyType = "CraftReady", CloseType = "CraftClose";
    /// <summary>A farmhand opened the kitchen's cooking page: check out cooking ingredients from that building's network.</summary>
    private const string KitchenOpenType = "KitchenOpen";
    private const string SnapType = "AutoSnap", SnapReplyType = "AutoSnapReply";
    private const string StartType = "AutoStart", CancelType = "AutoCancel", StockType = "AutoStock", DoneType = "AutoDone";

    /// <summary>Stacks a checkout may hold, so the game's sync of it stays small.</summary>
    public const int MaxCheckoutStacks = 300;

    /// <summary>Ticks the host waits after a close before putting items back, so the farmhand's last crafts have synced.</summary>
    private const int ReturnDelayTicks = 30;

    /// <summary>Prefix of the checkout global inventories (one per player).</summary>
    public const string CheckoutPrefix = Ids.Prefix + "Craft_";

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;
    private readonly CraftingService crafting;
    private readonly string modId;

    private int nextRequest;
    private readonly Dictionary<int, Action<object>> pending = new();
    private readonly CheckoutReturns returnsDue = new(ReturnDelayTicks);

    /// <summary>Farmhand: a checkout the host filled, waiting for the game to sync its items before the page opens.</summary>
    private (long Player, int Stacks, int Since, Action<Inventory> Ready)? syncWait;

    /// <summary>Longest a farmhand waits for the checkout to sync before opening the page anyway.</summary>
    private const int MaxSyncWaitTicks = 60 * 3;

    /// <summary>When each open request was sent (farmhand), to say so if the host never answers.</summary>
    private readonly Dictionary<int, (int Tick, string Type)> askedAt = new();

    /// <summary>How long a farmhand waits before saying the host hasn't answered (the request stays open).</summary>
    private const int SlowTicks = 60 * 5;

    /// <summary>Finds the network a kitchen in a building cooks from (set by the kitchen service).</summary>
    public Func<GameLocation, (LocationNetworks Loc, StardewEnergistics.Core.Graph.Network Net)?>? KitchenNetwork { get; set; }

    public CraftNet(IModHelper helper, IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power, CraftingService crafting, string modId)
    {
        this.helper = helper;
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
        this.crafting = crafting;
        this.modId = modId;
    }

    public sealed class Request
    {
        public int Id { get; set; }
        public string Location { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public string ItemId { get; set; } = "";
        public int Quality { get; set; }
        public int Count { get; set; }
        public int JobId { get; set; }
    }

    public sealed class Reply
    {
        public int Id { get; set; }
        /// <summary>Null when it worked, else the reason to show.</summary>
        public string? Error { get; set; }
        /// <summary>Crafting checkout: stacks the host put in, so the farmhand can wait for them to sync.</summary>
        public int Stacks { get; set; }
    }

    public sealed class RowDto
    {
        public string ItemId { get; set; } = "";
        public int Quality { get; set; }
        public long Count { get; set; }
    }

    public sealed class Snapshot
    {
        public int Id { get; set; }
        public string? Error { get; set; }
        public bool Advanced { get; set; }
        public List<RowDto> Rows { get; set; } = new();
        public string? Jobs { get; set; }
        public string? Rules { get; set; }
        /// <summary>Linked machines the network's autocraft can use (qualified IDs), for its machine recipes.</summary>
        public List<string> Machines { get; set; } = new();
    }

    public static string CheckoutId(long playerId) => CheckoutPrefix + playerId;

    private static Inventory Checkout(long playerId) => Game1.player.team.GetOrCreateGlobalInventory(CheckoutId(playerId));

    private static string OriginKey(long playerId) => $"{Ids.Data.CraftCheckout}/{playerId}";

    public void Register()
    {
        helper.Events.Multiplayer.ModMessageReceived += OnMessage;
        helper.Events.Multiplayer.PeerDisconnected += (_, e) =>
        {
            if (Context.IsMainPlayer)
                ReturnCheckout(e.Peer.PlayerID, "the player left");
        };
        helper.Events.GameLoop.DayEnding += (_, _) =>
        {
            if (Context.IsMainPlayer)
                ReturnAll("end of day");
        };
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (Context.IsMainPlayer)
                ReturnAll("loaded with items still checked out");
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
        {
            foreach (long player in returnsDue.TakeDue(Game1.ticks))
                ReturnCheckout(player, "crafting page closed");
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) => WarnIfSlow();
        helper.Events.GameLoop.UpdateTicked += (_, _) => OpenWhenSynced();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            pending.Clear();
            returnsDue.Clear();
            askedAt.Clear();
            syncWait = null;
        };
    }

    // ---- Farmhand side ----

    private void Ask(Request req, string type, Action<object> reply)
    {
        req.Id = ++nextRequest;
        pending[req.Id] = reply;
        askedAt[req.Id] = (Game1.ticks, type);
        monitor.Log($"Asked the host: {type} #{req.Id} at {req.Location} ({req.X}, {req.Y}).", LogLevel.Debug);
        helper.Multiplayer.SendMessage(req, type, new[] { modId }, new[] { Game1.MasterPlayer.UniqueMultiplayerID });
    }

    /// <summary>
    /// Tells the farmhand once if the host hasn't answered after a few seconds: usually the host runs an older
    /// Stardew Energistics without these messages, so the Craft button would otherwise seem to do nothing.
    /// </summary>
    private void WarnIfSlow()
    {
        if (askedAt.Count == 0)
            return;
        foreach (var (id, (tick, type)) in askedAt.ToList())
        {
            if (Game1.ticks - tick < SlowTicks)
                continue;
            askedAt.Remove(id);
            string? hostVersion = helper.Multiplayer.GetConnectedPlayer(Game1.MasterPlayer.UniqueMultiplayerID)?.GetMod(modId)?.Version?.ToString();
            Game1.showRedMessage(helper.Translation.Get("mp.hostNoCraft", new { version = hostVersion ?? "?" }));
            monitor.Log($"The host hasn't answered {type} #{id} after {SlowTicks / 60} seconds (host has Stardew Energistics {hostVersion ?? "missing"}).", LogLevel.Warn);
        }
    }

    private static Request At(GameLocation location, Vector2 tile) =>
        new() { Location = location.NameOrUniqueName, X = (int)tile.X, Y = (int)tile.Y };

    /// <summary>Asks the host to check out this player's ingredients; <paramref name="ready"/> gets the inventory to craft from.</summary>
    public void OpenCheckout(GameLocation location, Vector2 tile, Action<Inventory> ready, Action<string> failed)
    {
        long me = Game1.player.UniqueMultiplayerID;
        Ask(At(location, tile), OpenType, reply =>
        {
            var r = (Reply)reply;
            if (r.Error != null)
            {
                failed(r.Error);
                return;
            }
            // The answer can arrive before the checkout's items have synced; open once they're here.
            syncWait = (me, r.Stacks, Game1.ticks, ready);
            OpenWhenSynced();
        });
    }

    /// <summary>
    /// Asks the host to check out this player's cooking ingredients from the network in <paramref name="location"/>
    /// (the kitchen). <paramref name="failed"/> gets an empty message when the building simply has no network.
    /// </summary>
    public void OpenKitchenCheckout(GameLocation location, Action<Inventory> ready, Action<string> failed)
    {
        long me = Game1.player.UniqueMultiplayerID;
        var req = new Request { Location = location.NameOrUniqueName, X = -1, Y = -1 };
        Ask(req, KitchenOpenType, reply =>
        {
            var r = (Reply)reply;
            if (r.Error != null)
            {
                failed(r.Error);
                return;
            }
            syncWait = (me, r.Stacks, Game1.ticks, ready);
            OpenWhenSynced();
        });
    }

    /// <summary>Stacks in this player's synced checkout, or null if the game hasn't synced it yet (farmhand).</summary>
    private static int? SyncedStacks(long player)
    {
        var all = Game1.player.team.globalInventories;
        string id = CheckoutId(player);
        return all.ContainsKey(id) && all[id] is { } inv ? inv.Count(i => i != null) : null;
    }

    /// <summary>Opens the waiting crafting page once its checkout has synced (or after waiting long enough).</summary>
    private void OpenWhenSynced()
    {
        if (syncWait is not { } w)
            return;
        int? synced = SyncedStacks(w.Player);
        int waited = Game1.ticks - w.Since;
        if (!CheckoutSync.Ready(synced, w.Stacks, waited, MaxSyncWaitTicks))
            return;
        syncWait = null;
        if (synced == null || synced < w.Stacks)
            monitor.Log($"Crafting checkout hadn't fully synced after {waited} ticks ({synced?.ToString() ?? "none"} of {w.Stacks} stacks); opening anyway.", LogLevel.Warn);
        else
            monitor.Log($"Crafting checkout synced after {waited} ticks ({synced} stacks).", LogLevel.Trace);
        // Only now is the synced checkout certain to exist; creating it earlier made a local copy the host never fills.
        w.Ready(Checkout(w.Player));
    }

    /// <summary>The crafting page closed: the host puts the rest back.</summary>
    public void CloseCheckout() =>
        helper.Multiplayer.SendMessage(new Request(), CloseType, new[] { modId }, new[] { Game1.MasterPlayer.UniqueMultiplayerID });

    public void AskSnapshot(GameLocation location, Vector2 tile, Action<Snapshot> done) =>
        Ask(At(location, tile), SnapType, reply => done((Snapshot)reply));

    public void AskStart(GameLocation location, Vector2 tile, ItemKey key, int count, Action<string?> done)
    {
        var req = At(location, tile);
        req.ItemId = key.QualifiedId;
        req.Quality = key.Quality;
        req.Count = count;
        Ask(req, StartType, reply => done(((Reply)reply).Error));
    }

    public void AskCancel(GameLocation location, Vector2 tile, int jobId, Action<string?> done)
    {
        var req = At(location, tile);
        req.JobId = jobId;
        Ask(req, CancelType, reply => done(((Reply)reply).Error));
    }

    public void AskSetStock(GameLocation location, Vector2 tile, ItemKey key, int target, Action<string?> done)
    {
        var req = At(location, tile);
        req.ItemId = key.QualifiedId;
        req.Quality = key.Quality;
        req.Count = target;
        Ask(req, StockType, reply => done(((Reply)reply).Error));
    }

    private void Resolve(int id, object reply)
    {
        askedAt.Remove(id);
        monitor.Log($"The host answered #{id}.", LogLevel.Debug);
        if (pending.Remove(id, out var callback))
            callback(reply);
    }

    // ---- Messages ----

    private void OnMessage(object? sender, ModMessageReceivedEventArgs e)
    {
        if (e.FromModID != modId)
            return;
        try
        {
            switch (e.Type)
            {
                case OpenType when Context.IsMainPlayer:
                case KitchenOpenType when Context.IsMainPlayer:
                {
                    var req = e.ReadAs<Request>();
                    string? error;
                    int stacks = 0;
                    try
                    {
                        error = e.Type == KitchenOpenType ? HostOpenKitchen(req, e.FromPlayerID, out stacks) : HostOpen(req, e.FromPlayerID, out stacks);
                    }
                    catch (Exception ex)
                    {
                        // Always answer, so the farmhand's Craft button never just does nothing.
                        monitor.Log($"Crafting checkout for {e.FromPlayerID} failed: {ex}", LogLevel.Error);
                        error = T("mp.craftFailed");
                    }
                    monitor.Log($"Crafting checkout for {e.FromPlayerID} at {req.Location} ({req.X}, {req.Y}): {error ?? "ready"}.", LogLevel.Debug);
                    Send(new Reply { Id = req.Id, Error = error, Stacks = stacks }, ReadyType, e.FromPlayerID);
                    break;
                }
                case CloseType when Context.IsMainPlayer:
                    CheckoutClosed(e.FromPlayerID);
                    break;
                case SnapType when Context.IsMainPlayer:
                {
                    var req = e.ReadAs<Request>();
                    var snap = HostSnapshot(req);
                    snap.Id = req.Id;
                    Send(snap, SnapReplyType, e.FromPlayerID);
                    break;
                }
                case StartType when Context.IsMainPlayer:
                {
                    var req = e.ReadAs<Request>();
                    string? error = Home(req) is { } h ? crafting.Start(h.Loc, h.Net, new ItemKey(req.ItemId, req.Quality), req.Count) : T("terminal.noNetwork");
                    Send(new Reply { Id = req.Id, Error = error }, DoneType, e.FromPlayerID);
                    break;
                }
                case CancelType when Context.IsMainPlayer:
                {
                    var req = e.ReadAs<Request>();
                    string? error = Home(req) is { } h ? (crafting.Cancel(h.Loc, h.Net, req.JobId) ? null : T("terminal.noNetwork")) : T("terminal.noNetwork");
                    Send(new Reply { Id = req.Id, Error = error }, DoneType, e.FromPlayerID);
                    break;
                }
                case StockType when Context.IsMainPlayer:
                {
                    var req = e.ReadAs<Request>();
                    string? error = Home(req) is { } h ? crafting.SetStockRule(h.Loc, h.Net, new ItemKey(req.ItemId, req.Quality), req.Count) : T("terminal.noNetwork");
                    Send(new Reply { Id = req.Id, Error = error }, DoneType, e.FromPlayerID);
                    break;
                }

                case ReadyType:
                case DoneType:
                {
                    var r = e.ReadAs<Reply>();
                    Resolve(r.Id, r);
                    break;
                }
                case SnapReplyType:
                {
                    var r = e.ReadAs<Snapshot>();
                    Resolve(r.Id, r);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"Crafting message {e.Type} from {e.FromPlayerID} failed: {ex}", LogLevel.Error);
        }
    }

    private void Send(object msg, string type, long to) => helper.Multiplayer.SendMessage(msg, type, new[] { modId }, new[] { to });

    private string T(string key) => helper.Translation.Get(key);

    // ---- Host side ----

    private (LocationNetworks Loc, StardewEnergistics.Core.Graph.Network Net)? Home(Request req)
    {
        var location = Game1.getLocationFromName(req.Location) ?? Game1.getLocationFromName(req.Location, true);
        if (location == null)
            return null;
        var loc = networks.For(location);
        var n = loc.NetworkAt(new Vector2(req.X, req.Y));
        return n != null && loc.IsActive(n) ? networks.Home(loc, n) : null;
    }

    /// <summary>A farmhand closed their crafting page: put the checkout back shortly, once their last crafts synced.</summary>
    internal void CheckoutClosed(long player) => returnsDue.Closed(player, Game1.ticks);

    /// <summary>Whether a closed checkout is still waiting to go back (host).</summary>
    internal bool ReturnPending(long player) => returnsDue.IsPending(player);

    /// <summary>
    /// A farmhand opens their crafting page again: drop any return still due from the last close, or it would
    /// empty the checkout this open fills while the page is up.
    /// </summary>
    internal bool CancelPendingReturn(long player) => returnsDue.Opened(player);

    /// <summary>Fills the player's checkout. Returns null, or why it can't.</summary>
    private string? HostOpen(Request req, long player, out int stacks)
    {
        stacks = 0;
        if (Home(req) is not { } home)
            return T("terminal.noNetwork");
        if (!power.IsPowered(home.Loc, home.Net))
            return T("network.unpowered");
        var farmer = Game1.getFarmer(player);
        if (farmer == null)
            return T("terminal.noNetwork");

        CancelPendingReturn(player); // it goes back right now instead
        ReturnCheckout(player, "opened again"); // anything left from before goes back first
        var inv = FillCheckout(NetworkStorage.For(home.Loc, home.Net, disks), farmer, $"{req.Location}|{req.X}|{req.Y}");
        stacks = inv.Count(i => i != null);
        RackFlags.Update(networks, disks, req.Location);
        return null;
    }

    /// <summary>
    /// Fills the player's checkout with cooking ingredients from the network in the building they cook in.
    /// Returns null, "" when the building has no network (nothing to say), or why it can't.
    /// </summary>
    private string? HostOpenKitchen(Request req, long player, out int stacks)
    {
        stacks = 0;
        var location = Game1.getLocationFromName(req.Location) ?? Game1.getLocationFromName(req.Location, true);
        var farmer = Game1.getFarmer(player);
        if (location == null || farmer == null || KitchenNetwork?.Invoke(location) is not { } home)
            return "";
        if (!power.IsPowered(home.Loc, home.Net))
            return T("network.unpowered");
        CancelPendingReturn(player);
        ReturnCheckout(player, "opened again");
        var inv = FillCheckout(NetworkStorage.For(home.Loc, home.Net, disks), farmer, OriginOf(home.Loc, home.Net), cooking: true);
        stacks = inv.Count(i => i != null);
        return null;
    }

    /// <summary>Where a checkout goes back to: a tile of the network in its location (<see cref="ReturnCheckout"/> reads it).</summary>
    internal static string OriginOf(LocationNetworks loc, StardewEnergistics.Core.Graph.Network net)
    {
        var at = (net.Core ?? net.Blocks[0]).Pos;
        return $"{loc.Location.NameOrUniqueName}|{at.X}|{at.Y}";
    }

    /// <summary>Moves this farmer's recipe ingredients (cooking ones for the kitchen) from storage into their checkout. Returns the checkout.</summary>
    internal Inventory FillCheckout(NetworkStorage storage, Farmer farmer, string origin, bool cooking = false)
    {
        var inv = Checkout(farmer.UniqueMultiplayerID);
        inv.Clear();
        int stacks = storage.ExtractMatching(inv, RecipeSource.IngredientFilter(farmer, monitor, cooking), MaxCheckoutStacks);
        Game1.getFarm().modData[OriginKey(farmer.UniqueMultiplayerID)] = origin;
        monitor.Log($"Crafting checkout for {farmer.Name}: {stacks} stacks.", LogLevel.Trace);
        return inv;
    }

    /// <summary>Puts a checkout back into this storage. Returns what didn't fit (the caller drops it).</summary>
    internal List<Item> EmptyCheckoutInto(NetworkStorage storage, long player)
    {
        var inv = Checkout(player);
        var items = inv.Where(i => i != null && i.Stack > 0).ToList();
        inv.Clear();
        Game1.getFarm().modData.Remove(OriginKey(player));
        return storage.ReturnFromTemp(items);
    }

    /// <summary>Puts a player's checkout back into the network it came from (host).</summary>
    public void ReturnCheckout(long player, string why)
    {
        var farm = Game1.getFarm();
        string key = OriginKey(player);
        if (!Game1.player.team.globalInventories.ContainsKey(CheckoutId(player)))
        {
            farm.modData.Remove(key);
            return;
        }
        var inv = Checkout(player);
        var items = inv.Where(i => i != null && i.Stack > 0).ToList();
        inv.Clear();
        string? origin = farm.modData.TryGetValue(key, out string? raw) ? raw : null;
        farm.modData.Remove(key);
        if (items.Count == 0)
            return;

        GameLocation? location = null;
        var tile = Vector2.Zero;
        List<Item> leftovers = items!;
        if (origin?.Split('|') is { Length: 3 } parts && int.TryParse(parts[1], out int x) && int.TryParse(parts[2], out int y))
        {
            tile = new Vector2(x, y);
            location = Game1.getLocationFromName(parts[0]) ?? Game1.getLocationFromName(parts[0], true);
            var req = new Request { Location = parts[0], X = x, Y = y };
            if (Home(req) is { } home)
                leftovers = NetworkStorage.For(home.Loc, home.Net, disks).ReturnFromTemp(items);
        }

        // Nowhere to put them: drop them at the Terminal (or at the host's feet), never lose them.
        foreach (var item in leftovers)
        {
            if (location != null)
                Game1.createItemDebris(item, tile * 64 + new Vector2(32, 32), -1, location);
            else
                Game1.createItemDebris(item, Game1.player.getStandingPosition(), -1, Game1.player.currentLocation);
        }
        monitor.Log($"Crafting checkout of {player} returned ({why}): {items.Count} stacks, {leftovers.Count} dropped.", LogLevel.Debug);
    }

    private void ReturnAll(string why)
    {
        foreach (string id in Game1.player.team.globalInventories.Keys.Where(k => k.StartsWith(CheckoutPrefix)).ToList())
            if (long.TryParse(id.Substring(CheckoutPrefix.Length), out long player))
                ReturnCheckout(player, why);
    }

    private Snapshot HostSnapshot(Request req) =>
        Home(req) is { } home ? SnapshotOf(home.Loc, home.Net) : new Snapshot { Error = T("terminal.noNetwork") };

    /// <summary>What an online farmhand's autocraft screen shows for a network (host).</summary>
    internal Snapshot SnapshotOf(LocationNetworks loc, StardewEnergistics.Core.Graph.Network net)
    {
        var home = (Loc: loc, Net: net);
        var storage = NetworkStorage.For(home.Loc, home.Net, disks);
        var core = home.Net.Core != null ? home.Loc.ObjectOf(home.Net.Core) : null;
        return new Snapshot
        {
            Advanced = CraftingService.IsAdvanced(home.Net),
            Rows = storage.Rows().Where(r => r.Key != null)
                .Select(r => new RowDto { ItemId = r.Key!.Value.QualifiedId, Quality = r.Key.Value.Quality, Count = r.Count }).ToList(),
            Jobs = core != null ? JobQueueCodec.Encode(CraftingService.JobsOf(core)) : null,
            Rules = StockRuleCodec.Encode(CraftingService.StockRulesOf(home.Loc, home.Net)),
            Machines = CraftingService.MachineKinds(home.Loc, home.Net).ToList(),
        };
    }

    /// <summary>Turns a snapshot's rows into stock the planner can read.</summary>
    public static StockSnapshot StockOf(Snapshot s) => new(s.Rows.Select(r => (new ItemKey(r.ItemId, r.Quality), r.Count)));
}
