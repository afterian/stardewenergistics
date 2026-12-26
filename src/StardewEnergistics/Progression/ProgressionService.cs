using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Content;
using StardewEnergistics.Core.Graph;
using StardewEnergistics.Core.Progression;
using StardewEnergistics.Networks;
using StardewEnergistics.Power;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;

namespace StardewEnergistics.Progression;

/// <summary>Each morning: records tiers built, checks tier gates, and has Maru mail new blueprints.</summary>
internal sealed class ProgressionService
{
    private readonly ITranslationHelper i18n;
    private readonly IMonitor monitor;
    private readonly NetworkManager networks;
    private readonly PowerService power;

    public ProgressionService(ITranslationHelper i18n, IMonitor monitor, NetworkManager networks, PowerService power)
    {
        this.i18n = i18n;
        this.monitor = monitor;
        this.networks = networks;
        this.power = power;
    }

    public bool GatesEnabled { get; set; } = true;

    /// <summary>Tiers the local player has built.</summary>
    public static HashSet<TierId> TiersBuilt() => TiersBuilt(Game1.player);

    /// <summary>
    /// Tiers this player has built. In multiplayer each player earns their own: a tier counts once a network they own
    /// (or a group they're joined into) has it. The host writes these to the farm's modData, which every player reads.
    /// </summary>
    public static HashSet<TierId> TiersBuilt(Farmer player) =>
        BuiltTiers.Parse(Game1.getFarm().modData.TryGetValue(BuiltTiers.KeyFor(Ids.Data.TiersBuilt, player.UniqueMultiplayerID), out string? raw) ? raw : null);

    /// <summary>Records a tier as built for one player (host).</summary>
    public static void MarkBuilt(long playerId, TierId tier)
    {
        var farm = Game1.getFarm();
        string key = BuiltTiers.KeyFor(Ids.Data.TiersBuilt, playerId);
        if (BuiltTiers.With(farm.modData.TryGetValue(key, out string? raw) ? raw : null, tier) is { } updated)
            farm.modData[key] = updated;
    }

    /// <summary>Forgets every tier a player has built (self-test resets).</summary>
    public static void ClearBuilt(Farmer player) =>
        Game1.getFarm().modData.Remove(BuiltTiers.KeyFor(Ids.Data.TiersBuilt, player.UniqueMultiplayerID));

    /// <summary>
    /// Saves from before per-player tiers kept one farm-wide list: every player the save knows keeps those tiers (host, once).
    /// </summary>
    public void MigrateFarmWideTiers()
    {
        if (!Context.IsMainPlayer)
            return;
        var farm = Game1.getFarm();
        if (!farm.modData.TryGetValue(Ids.Data.TiersBuilt, out string? legacy))
            return;
        var players = Game1.getAllFarmers().Select(f => f.UniqueMultiplayerID);
        foreach (var (id, value) in BuiltTiers.SplitLegacy(legacy, players,
            id => farm.modData.TryGetValue(BuiltTiers.KeyFor(Ids.Data.TiersBuilt, id), out string? v) ? v : null))
            farm.modData[BuiltTiers.KeyFor(Ids.Data.TiersBuilt, id)] = value;
        farm.modData.Remove(Ids.Data.TiersBuilt);
        monitor.Log("Built tiers are now kept per player; every player keeps the farm's earlier ones.", LogLevel.Debug);
    }

    public ProgressSnapshot Snapshot(Farmer player) => new(
        MaruHearts: player.getFriendshipHeartLevelForNPC("Maru"),
        DeepestMineLevel: player.deepestMineLevel,
        DeepestSkullCavernLevel: System.Math.Max(0, MineShaft.lowestLevelReached - 120),
        CopperProcessorsCrafted: (int)player.stats.Get(Ids.StatCopperProcessors),
        HasIridiumBar: player.Items.ContainsId("(O)337"),
        ReachedGingerIsland: player.hasOrWillReceiveMail("Visited_Island"),
        // Qi's Walnut Room opens once the farm has found 100 Golden Walnuts.
        QiWalnutRoomOpen: Game1.netWorldState.Value.GoldenWalnutsFound >= 100,
        HasPrismaticShard: player.Items.ContainsId("(O)74"),
        TiersBuilt: TiersBuilt(player),
        LettersSent: ContentInjector.TiersWithMail.Where(t => player.hasOrWillReceiveMail(ContentInjector.MailId(t))).ToHashSet(),
        TalkedToMaru: TalkedTo(player, "Maru"));

    /// <summary>
    /// True once the player has talked to (or gifted) this villager: talking gives friendship points, so any points count.
    /// Points can fade back to 0 over many idle days, but Maru's letter is sent the morning after the talk and then stays.
    /// </summary>
    public static bool TalkedTo(Farmer player, string npc) =>
        player.friendshipData.TryGetValue(npc, out var f) && (f.Points > 0 || f.TalkedToToday || f.GiftsToday > 0);

    public void OnDayStarted()
    {
        if (Context.IsMainPlayer)
            RecordBuiltTiers();
        TeachOwedRecipes(Game1.player);
        SendLetters(Game1.player);
    }

    /// <summary>
    /// Teaches this player any recipe in a letter they've already read that they don't know: an update can move a recipe
    /// to an earlier letter. Each player (host, farmhand, split-screen) runs this for themselves, like the letters.
    /// </summary>
    public void TeachOwedRecipes(Farmer player)
    {
        var read = ContentInjector.TiersWithMail.Where(t => player.mailReceived.Contains(ContentInjector.MailId(t)));
        var owed = LetterRecipes.Owed(read, ContentInjector.RecipesFor, player.craftingRecipes.ContainsKey);
        if (owed.Count == 0)
            return;
        foreach (string id in owed)
            player.craftingRecipes.Add(id, 0);
        string names = string.Join(", ", owed.Select(id => new CraftingRecipe(id, isCookingRecipe: false).DisplayName));
        monitor.Log($"{player.Name} learned recipes missing from letters already read: {names}.", LogLevel.Info);
        Game1.addHUDMessage(new HUDMessage(i18n.Get("hud.recipesLearned", new { recipes = names }), HUDMessage.newQuest_type));
    }

    /// <summary>The host records tiers built before the night too, so farmhands see them when their morning starts.</summary>
    public void OnDayEnding()
    {
        if (Context.IsMainPlayer)
            RecordBuiltTiers();
    }

    /// <summary>Has Maru mail this player every tier letter they've earned. Each player (host, farmhand, split-screen) runs this for themselves.</summary>
    public void SendLetters(Farmer player)
    {
        var unlocked = new GateEvaluator(GatesEnabled).Unlocked(Snapshot(player));
        foreach (var tier in ContentInjector.TiersWithMail.Where(unlocked.Contains))
        {
            string mail = ContentInjector.MailId(tier);
            if (!player.hasOrWillReceiveMail(mail))
            {
                player.mailbox.Add(mail);
                monitor.Log($"Maru sent {player.Name} the {tier} blueprints.", LogLevel.Info);
            }
        }
    }

    private void RecordBuiltTiers()
    {
        foreach (var f in Game1.getAllFarmers())
            if (f.craftingRecipes.ContainsKey(Ids.ProcessorPress) && f.stats.Get(Ids.StatCopperProcessors) > 0)
                MarkBuilt(f.UniqueMultiplayerID, TierId.T1Components);

        foreach (var loc in networks.AllWithCores())
            RecordBuilt(loc);
    }

    /// <summary>Credits the tiers this location's networks show to the players who own them (host).</summary>
    public void RecordBuilt(LocationNetworks loc)
    {
        foreach (var n in loc.Graph.Networks.Where(n => n.Working))
        {
            if (!power.IsPowered(loc, n))
                continue;
            var built = new List<TierId>();
            if (n.OfKind(BlockKind.StorageRack).Any() && n.OfKind(BlockKind.Terminal).Any())
                built.Add(TierId.T2SimpleStorage);
            if (loc.ObjectsOf(n, BlockKind.MachineLink).Any(o => Machines.MachineLinkService.SettingsOf(o).Configured))
                built.Add(TierId.T3Automation);
            if (n.OfKind(BlockKind.CraftingRack).Any())
                built.Add(TierId.T4Autocrafting);
            if (n.OfKind(BlockKind.AdvCraftingRack).Any())
                built.Add(TierId.T6WholeFarm);

            // A building's own tiers go to its owner. Linking buildings counts for everyone in the group.
            long owner = NetworkOwners.OwnerOf(loc, n);
            foreach (var tier in built)
                MarkBuilt(owner, tier);
            if (loc.Manager.GroupOf(n) is { Members.Count: > 2 })
                foreach (long member in NetworkOwners.OwnersOfGroup(networks, loc, n))
                    MarkBuilt(member, TierId.T5LinkedBuildings);
        }
    }
}
