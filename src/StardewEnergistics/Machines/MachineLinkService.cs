using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using StardewEnergistics.Core.Geometry;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.Core.Machines;
using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewEnergistics.Storage;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Mods;
using SObject = StardewValley.Object;

namespace StardewEnergistics.Machines;

/// <summary>
/// Runs Machine Links (host): every 10 game minutes, once overnight for machines that finished, and about a second
/// after a machine is placed or a Link is added or changed (by any player), so a new chain starts at once.
/// Each Link feeds and empties its whole group of identical touching machines, per its settings.
/// Unpowered networks and unconfigured Links do nothing.
/// </summary>
internal sealed class MachineLinkService
{
    public const int NotSetUp = 0, Idle = 1, Working = 2, MissingInput = 3;

    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly DiskStore disks;
    private readonly PowerService power;
    private ITranslationHelper? i18n;

    /// <summary>Extra runs shortly after a change (about 3/4 s after it, at most one every 2 s).</summary>
    private readonly RunSoon soon = new(delayTicks: 45, minGapTicks: 120);

    /// <summary>Off while the self-test runs, so its steps decide exactly when Links run.</summary>
    public static bool RunSoonEnabled { get; set; } = true;

    public MachineLinkService(IMonitor monitor, NetworkManager networks, DiskStore disks, PowerService power)
    {
        this.monitor = monitor;
        this.networks = networks;
        this.disks = disks;
        this.power = power;
    }

    public void Register(IModHelper helper)
    {
        i18n = helper.Translation;
        // A machine placed beside a linked one joins its group: run soon instead of at the next 10-minute tick.
        helper.Events.World.ObjectListChanged += (_, e) =>
        {
            if (Context.IsMainPlayer && e.Added.Any(p => MachineDriver.IsMachine(p.Value)))
                RequestRun();
        };
        // A Link added, changed or taken off here or by another player.
        networks.Changed += RequestRun;
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
        {
            if (!Context.IsWorldReady || !Context.IsMainPlayer || !RunSoonEnabled || !soon.TakeDue(Game1.ticks))
                return;
            networks.Clear(); // read Links' latest settings (modData syncs without an event)
            RunAll(overnight: false);
            monitor.Log("Machine Links ran early after a machine or Link changed.", LogLevel.Trace);
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            soon.Clear();
            suspects.Clear();
            progress.Clear();
        };
    }

    private void RequestRun()
    {
        if (Context.IsWorldReady && Context.IsMainPlayer && RunSoonEnabled)
            soon.Request(Game1.ticks);
    }

    public static LinkSettings SettingsOf(SObject obj) => SettingsOf(obj.modData);

    /// <summary>A Link's settings from the modData of whatever it's on (an object, or the main Shipping Bin building).</summary>
    public static LinkSettings SettingsOf(ModDataDictionary data) =>
        LinkSettingsCodec.Decode(data.TryGetValue(Ids.Data.LinkSettings, out string? json) ? json : null);

    public static void SetSettings(ModDataDictionary data, LinkSettings s) => data[Ids.Data.LinkSettings] = LinkSettingsCodec.Encode(s);

    /// <summary>Machines handled and time taken by the last pass (for se_perf).</summary>
    public int LastMachines { get; private set; }
    public double LastMs { get; private set; }

    public void OnTimeChanged() => RunAll(overnight: false);

    public void OnDayEnding() => RunAll(overnight: true);

    private void RunAll(bool overnight)
    {
        if (!Context.IsMainPlayer)
            return;

        soon.Ran(Game1.ticks);
        var watch = Stopwatch.StartNew();
        int machines = 0;
        foreach (var loc in networks.AllWithCores())
        {
            foreach (var n in loc.Graph.Networks.Where(n => loc.IsActive(n)))
            {
                var links = loc.ObjectsOf(n, BlockKind.MachineLink).ToList();
                if (links.Count == 0)
                    continue;
                bool powered = power.IsPowered(loc, n);
                NetworkStorage? storage = null;
                foreach (var link in links)
                {
                    var settings = SettingsOf(link);
                    if (!settings.Configured)
                    {
                        link.modData[Ids.Data.LinkState] = NotSetUp.ToString();
                        continue;
                    }
                    if (!powered)
                    {
                        Note(link, T("link.note.noPower"));
                        continue;
                    }
                    if (!overnight && !settings.Schedule.IsActive(Game1.timeOfDay))
                        continue;

                    storage ??= NetworkStorage.For(loc, n, disks);
                    machines += RunLink(loc.Location, link, settings, storage);
                }
            }
        }

        LastMachines = machines;
        LastMs = watch.Elapsed.TotalMilliseconds;
        if (machines > 0)
            monitor.Log($"Machine Links: {machines} machines in {watch.Elapsed.TotalMilliseconds:0.00} ms{(overnight ? " (overnight)" : "")}.", LogLevel.Trace);
    }

    /// <summary>Machines seen stuck on the last pass (location, x, y); repaired if still stuck on the next.</summary>
    private readonly HashSet<(string, int, int)> suspects = new();

    /// <summary>Working machines' countdown when last seen (location, x, y) → (minutes left, game minute), to spot a clock that stopped.</summary>
    private readonly Dictionary<(string, int, int), (int Left, long At)> progress = new();

    private static long GameMinute => Game1.stats.DaysPlayed * 1440L + Utility.ConvertTimeToMinutes(Game1.timeOfDay);

    /// <summary>
    /// Logs (once per stall) a working machine whose countdown hasn't moved in two game hours although the game
    /// should be running it, with its state, so a playtest log shows what's wrong.
    /// </summary>
    private void WatchProgress(GameLocation location, TilePos pos, SObject machine)
    {
        var spot = (location.NameOrUniqueName, pos.X, pos.Y);
        if (machine.heldObject.Value == null || machine.readyForHarvest.Value || machine.MinutesUntilReady <= 0 || !machine.ShouldTimePassForMachine())
        {
            progress.Remove(spot);
            return;
        }
        long now = GameMinute;
        if (!progress.TryGetValue(spot, out var seen) || seen.Left != machine.MinutesUntilReady)
        {
            progress[spot] = (machine.MinutesUntilReady, now);
            return;
        }
        if (now - seen.At >= 120)
        {
            monitor.Log($"Machine Link: {machine.DisplayName} at {location.NameOrUniqueName} ({pos.X}, {pos.Y}) hasn't counted down in {now - seen.At} minutes "
                + $"(holds {machine.heldObject.Value.Name}, {machine.MinutesUntilReady} min left, in {machine.Location?.NameOrUniqueName ?? "no location"}).", LogLevel.Warn);
            progress[spot] = (machine.MinutesUntilReady, now);
        }
    }

    /// <summary>
    /// Feeds a machine a whole item from storage when no plain stack fits: flavoured Wine into a Cask, Jelly, Juice…
    /// "Wine" on the list means every flavour; keep-back counts them all, lower qualities go first.
    /// </summary>
    private bool LoadWhole(SObject machine, LinkSettings settings, NetworkStorage storage, out string? refused)
    {
        refused = null;
        var whole = storage.Rows().Where(r => r.Key == null).ToList();
        if (whole.Count == 0)
            return false;
        foreach (var rule in settings.Inputs)
        {
            string id = rule.Item.QualifiedId;
            var rows = whole.Where(r => r.Display.QualifiedItemId == id && (rule.AnyQuality || r.Display.Quality == rule.Item.Quality))
                .OrderBy(r => r.Display.Quality).ToList();
            if (rows.Count == 0)
                continue;
            long plain = storage.All().Where(a => a.Key.QualifiedId == id).Sum(a => a.Count);
            long usable = InputSelector.UsableWhole(settings, id, plain, rows.Sum(r => r.Count));
            foreach (var row in rows)
            {
                if (usable <= 0)
                    break;
                if (!MachineDriver.AcceptsWhole(machine, row.Display, storage))
                {
                    refused ??= row.Display.DisplayName;
                    monitor.Log($"Machine Link: {machine.DisplayName} at {machine.Location?.NameOrUniqueName} ({machine.TileLocation.X}, {machine.TileLocation.Y}) won't take {row.Display.Name} "
                        + $"(holds {machine.heldObject.Value?.Name ?? "nothing"}, {machine.MinutesUntilReady} min left, ready {machine.readyForHarvest.Value}).", LogLevel.Debug);
                    continue;
                }
                int n = (int)System.Math.Min(System.Math.Min(row.Count, usable), 999);
                Item? item = row.DiskId != null ? storage.TakeWhole(row.DiskId, row.Display, n)
                    : row.Chest != null ? storage.TakeFromChest(row.Chest, row.Display, n)
                    : null;
                if (item != null && MachineDriver.LoadWhole(machine, item, storage))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Why an idle machine got nothing: none of its inputs is in storage (beyond keep-back), or the machine refused what is.</summary>
    private string WhyWaiting(SObject machine, LinkSettings settings, NetworkStorage storage, string? refusedWhole)
    {
        if (refusedWhole != null)
            return T("link.note.refused", new { machine = machine.DisplayName, item = refusedWhole });
        foreach (var rule in settings.Inputs)
        {
            var key = storage.All().Where(a => a.Key.QualifiedId == rule.Item.QualifiedId && InputSelector.Usable(settings, storage, a.Key) > 0).Select(a => a.Key).FirstOrDefault();
            if (key.QualifiedId != null)
                return T("link.note.refused", new { machine = machine.DisplayName, item = StardewItemKeys.Create(key, 1).DisplayName });
        }
        string names = string.Join(", ", settings.Inputs.Select(r => StardewItemKeys.Create(new ItemKey(r.Item.QualifiedId), 1).DisplayName));
        return T("link.note.noStock", new { items = names });
    }

    private string T(string key, object? tokens = null) => i18n?.Get(key, tokens).ToString() ?? key;

    /// <summary>Writes what this run found for the Link screen (every player sees it), with the game time.</summary>
    private static void Note(SObject link, string text)
    {
        string line = $"{Game1.getTimeOfDayString(Game1.timeOfDay)}: {text}";
        if (link.modData.GetValueOrDefault(Ids.Data.LinkNote) != line)
            link.modData[Ids.Data.LinkNote] = line;
    }

    /// <summary>Feeds and empties one Link's group. Returns how many machines it looked at.</summary>
    private int RunLink(GameLocation location, SObject link, LinkSettings settings, NetworkStorage storage)
    {
        var start = new TilePos((int)link.TileLocation.X, (int)link.TileLocation.Y);
        var group = MachineGroupFinder.Group(start, p => MachineDriver.MachineIdAt(location, p.X, p.Y));

        bool anyWorking = false, anyMissing = false;
        int working = 0;
        string? waiting = null;
        foreach (var pos in group)
        {
            if (!location.objects.TryGetValue(new Microsoft.Xna.Framework.Vector2(pos.X, pos.Y), out var machine))
                continue;

            if (MachineDriver.Reattach(machine, location) is { } fixedWhat)
                monitor.Log($"Machine Link: {machine.DisplayName} at {location.NameOrUniqueName} ({pos.X}, {pos.Y}) was cut off from the game clock ({fixedWhat}); put right.", LogLevel.Info);
            WatchProgress(location, pos, machine);

            // A machine that sat in a state the game never leaves (busy-looking, never finishing) for two passes in a row
            // is put right, so it is collected and fed again without breaking and replacing it.
            if (MachineDriver.IsStuck(machine))
            {
                var spot = (location.NameOrUniqueName, pos.X, pos.Y);
                if (!suspects.Add(spot) && MachineDriver.Repair(machine))
                {
                    suspects.Remove(spot);
                    monitor.Log($"Machine Link: put right a stuck {machine.DisplayName} at {location.NameOrUniqueName} ({pos.X}, {pos.Y}).", LogLevel.Info);
                }
            }
            else if (suspects.Count > 0)
                suspects.Remove((location.NameOrUniqueName, pos.X, pos.Y));

            // Busy with an autocraft job: the Crafting Rack handles it. A claim on an empty machine is left over
            // (emptied by hand, or its job ended), so the Link takes the machine back.
            if (machine.modData.ContainsKey(Ids.Data.ForJob))
            {
                if (machine.heldObject.Value != null)
                {
                    anyWorking = true;
                    continue;
                }
                machine.modData.Remove(Ids.Data.ForJob);
            }

            // Storage full: whatever doesn't fit stays in the machine.
            if (settings.Output == OutputMode.ToStorage)
                MachineDriver.CollectInto(machine, storage);

            if (MachineDriver.IsIdle(machine))
            {
                string? refused = null;
                var key = InputSelector.Choose(settings, storage, k => MachineDriver.Accepts(machine, k, InputSelector.Usable(settings, storage, k), storage));
                if (key is { } k && MachineDriver.Load(machine, k, InputSelector.Usable(settings, storage, k), storage))
                {
                    anyWorking = true;
                    working++;
                }
                else if (key == null && LoadWhole(machine, settings, storage, out refused))
                {
                    anyWorking = true;
                    working++;
                }
                else
                {
                    anyMissing = true;
                    waiting ??= WhyWaiting(machine, settings, storage, key == null ? refused : null);
                }
            }
            else
            {
                anyWorking = true;
                working++;
            }
        }

        string note = T("link.note.working", new { working, count = group.Count });
        if (waiting != null)
            note += " " + waiting;
        Note(link, note);

        link.modData[Ids.Data.LinkState] = (anyWorking ? Working : anyMissing ? MissingInput : Idle).ToString();
        return group.Count;
    }
}
