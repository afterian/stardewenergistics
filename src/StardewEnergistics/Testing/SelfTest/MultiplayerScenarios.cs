using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Core.Progression;
using StardewEnergistics.Networks;
using StardewEnergistics.Progression;
using StardewValley;

namespace StardewEnergistics.Testing.SelfTest;

/// <summary>Multiplayer rules that can be played in one game (docs/multiplayer-plan.md).</summary>
internal static class MultiplayerScenarios
{
    /// <summary>An ID no real player has: stands in for a farmhand who owns a network.</summary>
    private const long Farmhand = 7_000_000_000_000_111;

    private static string Key(long id) => BuiltTiers.KeyFor(Ids.Data.TiersBuilt, id);

    /// <summary>
    /// Each player earns their own tiers: a network's tiers go to its owner only, the farmhouse belongs to the host,
    /// the old farm-wide list is shared out to every player once, and the gates read the player's own list.
    /// </summary>
    public static IEnumerable<object?> Progression(SelfTestContext c)
    {
        var farm = Game1.getFarm();
        long me = c.Player.UniqueMultiplayerID;
        string? myBefore = farm.modData.TryGetValue(Key(me), out string? v) ? v : null;
        string? legacyBefore = farm.modData.TryGetValue(Ids.Data.TiersBuilt, out string? l) ? l : null;
        try
        {
            c.Step("owners: farmhouse is the host's");
            if (Game1.getLocationFromName("FarmHouse") is { } house)
                c.CheckEqual("farmhouse network owner is the host", NetworkOwners.Host, NetworkOwners.OwnerOf(house, null));

            c.Step("a farmhand's network earns the farmhand's tier, not mine");
            ProgressionService.ClearBuilt(c.Player);
            farm.modData.Remove(Key(Farmhand));
            var (core, _, _, _) = c.BuildBasicNetwork();
            core.owner.Value = Farmhand;
            c.S.Networks.Invalidate(c.Loc);
            var n = c.Nets.NetworkAt(c.T(0, 0));
            c.Require("basic network found", n != null);
            c.CheckEqual("network owner follows the Core's placer", Farmhand, NetworkOwners.OwnerOf(c.Nets, n!));
            c.S.Progression.RecordBuilt(c.Nets);
            c.Check("farmhand: storage tier built",
                BuiltTiers.Parse(farm.modData.TryGetValue(Key(Farmhand), out string? fh) ? fh : null).Contains(TierId.T2SimpleStorage));
            c.Check("me: storage tier not built by someone else's network", !ProgressionService.TiersBuilt(c.Player).Contains(TierId.T2SimpleStorage));

            c.Step("my own network earns my tier");
            core.owner.Value = me;
            c.S.Networks.Invalidate(c.Loc);
            c.S.Progression.RecordBuilt(c.Nets);
            c.Check("me: storage tier built", ProgressionService.TiersBuilt(c.Player).Contains(TierId.T2SimpleStorage));
            c.Check("gates read my own list", c.S.Progression.Snapshot(c.Player).TiersBuilt.Contains(TierId.T2SimpleStorage));

            c.Step("an old farm-wide list is shared out to every player once");
            ProgressionService.ClearBuilt(c.Player);
            farm.modData[Ids.Data.TiersBuilt] = "1,2,3";
            c.S.Progression.MigrateFarmWideTiers();
            var mine = ProgressionService.TiersBuilt(c.Player);
            c.Check("me: kept the farm's old tiers", new[] { TierId.T1Components, TierId.T2SimpleStorage, TierId.T3Automation }.All(mine.Contains),
                string.Join(",", mine));
            c.Check("old farm-wide list removed", !farm.modData.ContainsKey(Ids.Data.TiersBuilt));
        }
        finally
        {
            farm.modData.Remove(Key(Farmhand));
            if (myBefore != null)
                farm.modData[Key(me)] = myBefore;
            else
                farm.modData.Remove(Key(me));
            if (legacyBefore != null)
                farm.modData[Ids.Data.TiersBuilt] = legacyBefore;
        }
        yield break;
    }
}
