using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewEnergistics.Storage;
using StardewEnergistics.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewEnergistics.Multiplayer;

/// <summary>
/// Terminal requests from online farmhands, answered by the host. Plain stackable items travel as an ID and a count.
/// Every other item (flavoured jams and wines, enchanted tools, rings, coloured items…) travels as the real item
/// through the farmhand's two handoff boxes (<see cref="Handoff"/>), so a farmhand can store, see and take anything
/// the host can.
/// </summary>
internal sealed class TerminalNet
{
    private const string RefreshType = "TermRefresh", RowsType = "TermRows";
    private const string TakeType = "TermTake", GivenType = "TermGiven";
    private const string PutType = "TermPut", LeftType = "TermLeft";
    private const string DiskInfoType = "DiskInfo", DiskInfoReplyType = "DiskInfoReply";
    private const string BoxType = "TermBox", BoxReadyType = "TermBoxReady";
    private const string PutWholeType = "TermPutWhole", PutWholeReplyType = "TermPutWholeReply";
    private const string TakeRowType = "TermTakeRow";

    /// <summary>Prefixes of each farmhand's handoff boxes (game global inventories, synced and saved with the farm).</summary>
    public const string ToHostPrefix = Ids.Prefix + "ToHost_", ToPlayerPrefix = Ids.Prefix + "ToPlayer_";

    /// <summary>How long a farmhand waits for the host before saying it hasn't answered (the request stays open).</summary>
    private const int SlowTicks = 60 * 5;

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;
    private readonly string modId;

    private int nextRequest;
    private readonly Dictionary<int, Action<object>> pending = new();
    private readonly Dictionary<int, int> askedAt = new();

    /// <summary>Host: farmhands' whole-item puts waiting for the item to sync into their box, oldest first.</summary>
    private readonly Dictionary<long, List<(Request Req, int Since)>> pendingPuts = new();

    /// <summary>Host: since when each farmhand's box has held items no put is waiting for.</summary>
    private readonly Dictionary<long, int> strayed = new();

    /// <summary>Farmhand: a whole item waiting for the host to make this player's boxes.</summary>
    private (Item Item, Request Req, Action<Item?> Done, int Since)? boxWait;

    public TerminalNet(IModHelper helper, IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power, string modId)
    {
        this.helper = helper;
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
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
        /// <summary>For taking a whole item or a linked chest's item: the row as the host sent it.</summary>
        public RowDto? Row { get; set; }
    }

    /// <summary>
    /// One Terminal row for a farmhand. A plain item has only an ID, quality and count. A whole item on a disk also
    /// has <see cref="DiskId"/> and its place in the disk's inventory; an item in a linked chest has the chest's tile.
    /// </summary>
    public sealed class RowDto
    {
        public string ItemId { get; set; } = "";
        public int Quality { get; set; }
        public long Count { get; set; }
        public string? DiskId { get; set; }
        public int Index { get; set; }
        public string? ChestLocation { get; set; }
        public int ChestX { get; set; }
        public int ChestY { get; set; }

        public bool Plain => DiskId == null && ChestLocation == null;
    }

    /// <summary>The answer to a farmhand's whole-item put: null when it was stored, else the message to show.</summary>
    public sealed class PutReply
    {
        public int Id { get; set; }
        public string? Error { get; set; }
    }

    public sealed class RowsReply
    {
        public int Id { get; set; }
        public List<RowDto> Rows { get; set; } = new();
        public TerminalStatus? Status { get; set; }
    }

    /// <summary>What's on one disk, for a farmhand's "disk inserted" message. MaxKinds is -1 for unlimited.</summary>
    public sealed class DiskInfoReply
    {
        public int Id { get; set; }
        public int Kinds { get; set; }
        public int MaxKinds { get; set; }
        public long Items { get; set; }
        public long MaxItems { get; set; }
    }

    public sealed class CountReply
    {
        public int Id { get; set; }
        public string ItemId { get; set; } = "";
        public int Quality { get; set; }
        public int Count { get; set; }
    }

    public void Register()
    {
        helper.Events.Multiplayer.ModMessageReceived += OnMessage;
        helper.Events.GameLoop.UpdateTicked += (_, _) => WarnIfSlow();
        helper.Events.GameLoop.UpdateTicked += (_, e) =>
        {
            if (!Context.IsWorldReady)
                return;
            if (Context.IsMainPlayer)
                HostTick();
            else
            {
                DropWhenBoxReady();
                if (e.IsMultipleOf(15))
                    CollectFromHost();
            }
        };
        helper.Events.GameLoop.DayEnding += (_, _) =>
        {
            if (Context.IsMainPlayer)
                ReturnAllStrays("end of day");
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            pending.Clear();
            askedAt.Clear();
            pendingPuts.Clear();
            strayed.Clear();
            boxWait = null;
        };
    }

    /// <summary>Tells the farmhand once if the host hasn't answered a request after a few seconds (e.g. the host lacks the mod).</summary>
    private void WarnIfSlow()
    {
        if (askedAt.Count == 0)
            return;
        foreach (var (id, at) in askedAt.ToList())
        {
            if (Game1.ticks - at < SlowTicks)
                continue;
            askedAt.Remove(id);
            Game1.showRedMessage(helper.Translation.Get("mp.hostSlow"));
            monitor.Log($"The host hasn't answered request {id} after {SlowTicks / 60} seconds.", LogLevel.Warn);
        }
    }

    /// <summary>Asks the host what's on a disk (online farmhands only hold the disk's ID).</summary>
    public void AskDiskInfo(string diskId, DiskTier tier, Action<DiskInfoReply> done) =>
        Ask(new Request { ItemId = diskId, Quality = (int)tier }, DiskInfoType, reply => done((DiskInfoReply)reply));

    /// <summary>A backend for an online farmhand's Terminal at this tile.</summary>
    public ITerminalBackend RemoteBackend(GameLocation location, Vector2 tile) => new Remote(this, location.NameOrUniqueName, (int)tile.X, (int)tile.Y);

    private void Send(object msg, string type, long to) => helper.Multiplayer.SendMessage(msg, type, new[] { modId }, new[] { to });

    private int Ask(Request req, string type, Action<object> reply)
    {
        req.Id = ++nextRequest;
        pending[req.Id] = reply;
        askedAt[req.Id] = Game1.ticks;
        Send(req, type, Game1.MasterPlayer.UniqueMultiplayerID);
        return req.Id;
    }

    private void OnMessage(object? sender, ModMessageReceivedEventArgs e)
    {
        if (e.FromModID != modId)
            return;

        switch (e.Type)
        {
            // Host side.
            case RefreshType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                var reply = new RowsReply { Id = req.Id };
                if (Storage(req, out var storage, out var loc, out var net))
                {
                    reply.Rows = RowsOf(storage!);
                    reply.Status = LocalTerminalBackend.StatusOf(loc!, net!, storage, power);
                }
                Send(reply, RowsType, e.FromPlayerID);
                break;
            }
            case TakeType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                int given = 0;
                if (Storage(req, out var storage, out _, out _))
                    given = storage!.Take(new ItemKey(req.ItemId, req.Quality), req.Count)?.Stack ?? 0;
                RackFlags.Update(networks, disks, req.Location);
                Send(new CountReply { Id = req.Id, ItemId = req.ItemId, Quality = req.Quality, Count = given }, GivenType, e.FromPlayerID);
                break;
            }
            case PutType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                int left = req.Count;
                if (Storage(req, out var storage, out _, out _))
                    left = storage!.Put(StardewItemKeys.Create(new ItemKey(req.ItemId, req.Quality), req.Count))?.Stack ?? 0;
                RackFlags.Update(networks, disks, req.Location);
                Send(new CountReply { Id = req.Id, ItemId = req.ItemId, Quality = req.Quality, Count = left }, LeftType, e.FromPlayerID);
                break;
            }

            case BoxType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                EnsureBoxes(e.FromPlayerID);
                Send(new PutReply { Id = req.Id }, BoxReadyType, e.FromPlayerID);
                break;
            }
            case PutWholeType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                if (!pendingPuts.TryGetValue(e.FromPlayerID, out var list))
                    pendingPuts[e.FromPlayerID] = list = new List<(Request, int)>();
                list.Add((req, Game1.ticks));
                HostTick(); // stores at once if the item has already synced
                break;
            }
            case TakeRowType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                int given = 0;
                if (req.Row != null && Storage(req, out var storage, out _, out _))
                {
                    var item = TakeRow(storage!, req.Row, req.Count);
                    if (item != null)
                    {
                        given = item.Stack;
                        SendToPlayer(e.FromPlayerID, item);
                    }
                }
                RackFlags.Update(networks, disks, req.Location);
                monitor.Log($"Farmhand {e.FromPlayerID} took {given} {req.Row?.ItemId} at {req.Location} ({req.X}, {req.Y}).", LogLevel.Trace);
                Send(new CountReply { Id = req.Id, ItemId = req.Row?.ItemId ?? "", Count = given }, GivenType, e.FromPlayerID);
                break;
            }

            case DiskInfoType when Context.IsMainPlayer:
            {
                var req = e.ReadAs<Request>();
                var d = disks.Get(req.ItemId, (DiskTier)req.Quality);
                Send(new DiskInfoReply
                {
                    Id = req.Id,
                    Kinds = d.KindsUsed,
                    MaxKinds = d.Spec.UnlimitedKinds ? -1 : d.Spec.MaxKinds,
                    Items = d.TotalItems,
                    MaxItems = d.Spec.MaxItems,
                }, DiskInfoReplyType, e.FromPlayerID);
                break;
            }

            // Farmhand side.
            case DiskInfoReplyType:
                Resolve(e.ReadAs<DiskInfoReply>().Id, e.ReadAs<DiskInfoReply>());
                break;
            case BoxReadyType:
            case PutWholeReplyType:
            {
                var reply = e.ReadAs<PutReply>();
                Resolve(reply.Id, reply);
                break;
            }
            case RowsType:
                Resolve(e.ReadAs<RowsReply>().Id, e.ReadAs<RowsReply>());
                break;
            case GivenType:
            case LeftType:
            {
                var reply = e.ReadAs<CountReply>();
                Resolve(reply.Id, reply);
                break;
            }
        }
    }

    private void Resolve(int id, object reply)
    {
        askedAt.Remove(id);
        if (pending.Remove(id, out var callback))
            callback(reply);
    }

    private bool Storage(Request req, out NetworkStorage? storage, out LocationNetworks? loc, out StardewEnergistics.Core.Graph.Network? net)
    {
        storage = null;
        loc = null;
        net = null;
        var location = Game1.getLocationFromName(req.Location) ?? Game1.getLocationFromName(req.Location, true);
        if (location == null)
            return false;
        loc = networks.For(location);
        net = loc.NetworkAt(new Vector2(req.X, req.Y));
        if (net == null || !loc.IsActive(net))
            return false;
        storage = NetworkStorage.For(loc, net, disks);
        return true;
    }

    // ---- Rows and whole items (host) ----

    /// <summary>Every row of a network's storage, as a farmhand's Terminal shows it.</summary>
    internal static List<RowDto> RowsOf(NetworkStorage storage)
    {
        var rows = new List<RowDto>();
        foreach (var r in storage.Rows())
        {
            if (r.Key is { } key)
            {
                rows.Add(new RowDto { ItemId = key.QualifiedId, Quality = key.Quality, Count = r.Count });
            }
            else if (r.DiskId is { } diskId)
            {
                int index = DiskStore.WholeItems(diskId).IndexOf(r.Display);
                if (index >= 0)
                    rows.Add(new RowDto { ItemId = r.Display.QualifiedItemId, Quality = r.Display.Quality, Count = r.Count, DiskId = diskId, Index = index });
            }
            else if (r.Chest is { } chest && chest.Location != null)
            {
                int index = chest.Items.IndexOf(r.Display);
                if (index >= 0)
                {
                    rows.Add(new RowDto
                    {
                        ItemId = r.Display.QualifiedItemId,
                        Quality = r.Display.Quality,
                        Count = r.Count,
                        ChestLocation = chest.Location.NameOrUniqueName,
                        ChestX = (int)chest.TileLocation.X,
                        ChestY = (int)chest.TileLocation.Y,
                        Index = index,
                    });
                }
            }
        }
        return rows;
    }

    /// <summary>Takes up to <paramref name="count"/> of the item a farmhand's row stands for. Null if it's gone or moved.</summary>
    internal static Item? TakeRow(NetworkStorage storage, RowDto row, int count)
    {
        if (count <= 0)
            return null;
        if (row.Plain)
            return storage.Take(new ItemKey(row.ItemId, row.Quality), count);
        if (row.DiskId is { } diskId)
        {
            var inv = DiskStore.WholeItems(diskId);
            var item = row.Index >= 0 && row.Index < inv.Count ? inv[row.Index] : null;
            return item != null && item.QualifiedItemId == row.ItemId ? storage.TakeWhole(diskId, item, count) : null;
        }
        var chest = storage.Chests.FirstOrDefault(c => c.Location?.NameOrUniqueName == row.ChestLocation
            && (int)c.TileLocation.X == row.ChestX && (int)c.TileLocation.Y == row.ChestY);
        var found = chest != null && row.Index >= 0 && row.Index < chest.Items.Count ? chest.Items[row.Index] : null;
        return found != null && found.QualifiedItemId == row.ItemId ? storage.TakeFromChest(chest!, found, count) : null;
    }

    public static string ToHostId(long player) => ToHostPrefix + player;
    public static string ToPlayerId(long player) => ToPlayerPrefix + player;

    /// <summary>A global inventory if it exists. Never creates one: a farmhand's would be a local copy the host never sees.</summary>
    private static StardewValley.Inventories.Inventory? Find(string id)
    {
        var all = Game1.player.team.globalInventories;
        return all.ContainsKey(id) ? all[id] : null;
    }

    /// <summary>Host: makes a farmhand's two handoff boxes.</summary>
    internal static void EnsureBoxes(long player)
    {
        Game1.player.team.GetOrCreateGlobalInventory(ToHostId(player));
        Game1.player.team.GetOrCreateGlobalInventory(ToPlayerId(player));
    }

    /// <summary>Host: hands an item to a farmhand (their game moves it into their backpack).</summary>
    internal static void SendToPlayer(long player, Item item) =>
        Game1.player.team.GetOrCreateGlobalInventory(ToPlayerId(player)).Add(item);

    /// <summary>
    /// Host: stores everything in a farmhand's to-host box. What doesn't fit goes back to the player.
    /// Returns null when all of it was stored, else the message for the farmhand.
    /// </summary>
    internal string? StoreFromBox(long player, NetworkStorage? storage)
    {
        var box = Find(ToHostId(player));
        if (box == null)
            return null;
        var items = box.Where(i => i != null).ToList();
        string? error = null;
        foreach (var item in items)
        {
            box.Remove(item!);
            var left = storage != null ? storage.Put(item!) : item;
            if (left == null || left.Stack <= 0)
                continue;
            error ??= storage == null ? "terminal.noNetwork" : ReasonNotStored(storage, left);
            SendToPlayer(player, left);
        }
        return error;
    }

    /// <summary>Why storage refused an item (same messages as the host's own Terminal).</summary>
    private static string ReasonNotStored(NetworkStorage storage, Item item)
    {
        var d = storage.Disks.Disks;
        return StoreRefusals.Why(!DiskStore.IsDisk(item), d.Count, d.Sum(x => x.KindsUsed), d.Sum(x => x.Spec.UnlimitedKinds ? 0 : x.Spec.MaxKinds),
            d.Any(x => x.HasKind(item.QualifiedItemId))) switch
        {
            StoreRefusal.CantStore => "terminal.cantStore",
            StoreRefusal.NoDisks => "terminal.noDisks",
            StoreRefusal.KindsFull => "terminal.kindsFull",
            _ => "terminal.full",
        };
    }

    /// <summary>Host, every tick: stores farmhands' whole items once they've synced, and sends back strays.</summary>
    private void HostTick()
    {
        foreach (var (player, list) in pendingPuts.ToList())
        {
            if (list.Count == 0)
            {
                pendingPuts.Remove(player);
                continue;
            }
            var (req, since) = list[0];
            var inBox = Find(ToHostId(player))?.Where(i => i != null).Select(i => i!.QualifiedItemId).ToList() ?? new List<string>();
            if (!Handoff.HostReady(inBox, req.ItemId, Game1.ticks - since))
                continue;
            list.RemoveAt(0);
            string? error;
            if (inBox.Count == 0)
            {
                error = "mp.putLate";
                monitor.Log($"Farmhand {player}'s {req.ItemId} never reached the host's box; it goes back to them if it turns up.", LogLevel.Warn);
            }
            else
            {
                error = StoreFromBox(player, Storage(req, out var storage, out _, out _) ? storage : null);
                RackFlags.Update(networks, disks, req.Location);
                monitor.Log($"Stored farmhand {player}'s {req.ItemId} at {req.Location} ({req.X}, {req.Y}): {error ?? "ok"}.", LogLevel.Trace);
            }
            Send(new PutReply { Id = req.Id, Error = error }, PutWholeReplyType, player);
        }

        // Items in a box no put waits for (e.g. one that synced after the host answered) go back to the player.
        if (Game1.ticks % 60 != 0)
            return;
        foreach (string id in Game1.player.team.globalInventories.Keys.Where(k => k.StartsWith(ToHostPrefix)).ToList())
        {
            if (!long.TryParse(id.Substring(ToHostPrefix.Length), out long player))
                continue;
            bool any = Find(id)?.Any(i => i != null) == true;
            if (!any)
            {
                strayed.Remove(player);
                continue;
            }
            bool waiting = pendingPuts.TryGetValue(player, out var list) && list.Count > 0;
            if (waiting || !strayed.ContainsKey(player))
                strayed[player] = Game1.ticks;
            if (Handoff.ReturnOrphans(waiting, Game1.ticks - strayed[player]))
                ReturnStrays(player, "nothing was waiting for them");
        }
    }

    private void ReturnStrays(long player, string why)
    {
        var box = Find(ToHostId(player));
        if (box == null)
            return;
        var items = box.Where(i => i != null).ToList();
        foreach (var item in items)
        {
            box.Remove(item!);
            SendToPlayer(player, item!);
        }
        strayed.Remove(player);
        if (items.Count > 0)
            monitor.Log($"Sent {items.Count} stray item(s) in farmhand {player}'s box back to them ({why}).", LogLevel.Debug);
    }

    private void ReturnAllStrays(string why)
    {
        pendingPuts.Clear();
        foreach (string id in Game1.player.team.globalInventories.Keys.Where(k => k.StartsWith(ToHostPrefix)).ToList())
            if (long.TryParse(id.Substring(ToHostPrefix.Length), out long player))
                ReturnStrays(player, why);
    }

    // ---- Whole items (farmhand) ----

    /// <summary>Farmhand: stores a whole item through this player's to-host box (asking the host to make it first).</summary>
    private void PutWhole(Request req, Item item, Action<Item?> done)
    {
        req.ItemId = item.QualifiedItemId;
        req.Quality = item.Quality;
        req.Count = item.Stack;
        boxWait = (item, req, done, Game1.ticks);
        if (Find(ToHostId(Game1.player.UniqueMultiplayerID)) != null)
        {
            DropWhenBoxReady();
            return;
        }
        Ask(new Request { Location = req.Location, X = req.X, Y = req.Y }, BoxType, _ => DropWhenBoxReady());
    }

    /// <summary>Farmhand: once the box has synced, puts the waiting item in it and tells the host.</summary>
    private void DropWhenBoxReady()
    {
        if (boxWait is not { } w)
            return;
        var box = Find(ToHostId(Game1.player.UniqueMultiplayerID));
        if (box == null)
        {
            if (Game1.ticks - w.Since < Handoff.MaxWaitTicks)
                return;
            boxWait = null;
            Game1.showRedMessage(helper.Translation.Get("mp.hostSlow"));
            w.Done(w.Item); // never made it out of the backpack
            return;
        }
        boxWait = null;
        box.Add(w.Item);
        Ask(w.Req, PutWholeType, reply =>
        {
            var r = (PutReply)reply;
            if (r.Error != null)
                Game1.showRedMessage(helper.Translation.Get(r.Error));
            w.Done(null); // anything that didn't fit comes back through the to-player box
        });
    }

    /// <summary>Farmhand: moves everything the host handed over into the backpack.</summary>
    private void CollectFromHost()
    {
        var box = Find(ToPlayerId(Game1.player.UniqueMultiplayerID));
        if (box == null)
            return;
        foreach (var item in box.Where(i => i != null).ToList())
        {
            box.Remove(item!);
            TerminalItems.Give(item!);
        }
    }

    /// <summary>Farmhand: what a whole or chest row looks like, from the synced disk inventory or chest when it's here.</summary>
    private static Item DisplayOf(RowDto row)
    {
        Item? real = null;
        if (row.DiskId != null && Find(DiskStore.WholePrefix + row.DiskId) is { } inv && row.Index >= 0 && row.Index < inv.Count)
            real = inv[row.Index];
        else if (row.ChestLocation != null && Game1.getLocationFromName(row.ChestLocation) is { } l
            && l.objects.TryGetValue(new Vector2(row.ChestX, row.ChestY), out var o) && o is StardewValley.Objects.Chest c
            && row.Index >= 0 && row.Index < c.Items.Count)
            real = c.Items[row.Index];
        return real != null && real.QualifiedItemId == row.ItemId ? real.getOne() : ItemRegistry.Create(row.ItemId, 1, row.Quality);
    }

    /// <summary>The farmhand's side of a Terminal.</summary>
    private sealed class Remote : ITerminalBackend
    {
        private readonly TerminalNet net;
        private readonly string location;
        private readonly int x, y;

        public Remote(TerminalNet net, string location, int x, int y)
        {
            this.net = net;
            this.location = location;
            this.x = x;
            this.y = y;
        }

        public bool CanCraft => true; // through the host's crafting checkout (CraftNet)

        private Request Req(string itemId = "", int quality = 0, int count = 0) =>
            new() { Location = location, X = x, Y = y, ItemId = itemId, Quality = quality, Count = count };

        public void Refresh(Action<IReadOnlyList<TerminalRow>, TerminalStatus> done) =>
            net.Ask(Req(), RefreshType, reply =>
            {
                var r = (RowsReply)reply;
                var rows = r.Rows.Select(row => row.Plain
                    ? new TerminalRow(new ItemKey(row.ItemId, row.Quality), StardewItemKeys.Create(new ItemKey(row.ItemId, row.Quality), 1), row.Count)
                    : new TerminalRow(new RemoteRow(row), DisplayOf(row), row.Count)).ToList();
                done(rows, r.Status ?? new TerminalStatus(false, 0, 0, 0, 0, 0, 0, 0));
            });

        public void Take(TerminalRow row, int count, Action done)
        {
            if (row.Handle is RemoteRow remote)
            {
                // The host hands the real item over through this player's to-player box.
                var req = Req(remote.Row.ItemId, remote.Row.Quality, count);
                req.Row = remote.Row;
                net.Ask(req, TakeRowType, _ => done());
                return;
            }
            if (row.Handle is not ItemKey key)
            {
                done();
                return;
            }
            net.Ask(Req(key.QualifiedId, key.Quality, count), TakeType, reply =>
            {
                var r = (CountReply)reply;
                if (r.Count > 0)
                    TerminalItems.Give(StardewItemKeys.Create(new ItemKey(r.ItemId, r.Quality), r.Count));
                done();
            });
        }

        public void Put(Item item, Action<Item?> done)
        {
            if (!StardewItemKeys.TryGetKey(item, out var key))
            {
                if (DiskStore.IsDisk(item))
                    done(item); // a disk can't go inside a disk
                else
                    net.PutWhole(Req(), item, done);
                return;
            }
            net.Ask(Req(key.QualifiedId, key.Quality, item.Stack), PutType, reply =>
            {
                var r = (CountReply)reply;
                done(r.Count > 0 ? StardewItemKeys.Create(key, r.Count) : null);
            });
        }
    }
}

/// <summary>A farmhand's Terminal row for a whole item on a disk or an item in a linked chest.</summary>
internal sealed record RemoteRow(TerminalNet.RowDto Row);
