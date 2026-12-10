using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Core.Crafting;

/// <summary>The recipes a player knows, indexed by output item.</summary>
public sealed class RecipeBook
{
    private readonly Dictionary<string, List<RecipeDef>> byOutput = new();
    private readonly List<RecipeDef> all = new();

    public RecipeBook(IEnumerable<RecipeDef> recipes)
    {
        foreach (var r in recipes)
        {
            all.Add(r);
            if (!byOutput.TryGetValue(r.Out.Item.QualifiedId, out var list))
                byOutput[r.Out.Item.QualifiedId] = list = new List<RecipeDef>();
            list.Add(r);
        }
    }

    /// <summary>Every item some recipe makes, in the order first added.</summary>
    public IEnumerable<ItemKey> Outputs => byOutput.Keys.Select(id => new ItemKey(id));

    /// <summary>Recipes that make this item, in the order they were added.</summary>
    public IReadOnlyList<RecipeDef> Making(ItemKey item) =>
        byOutput.TryGetValue(item.QualifiedId, out var list) ? list : Array.Empty<RecipeDef>();

    /// <summary>Every recipe, in the order added.</summary>
    public IReadOnlyList<RecipeDef> All => all;

    /// <summary>
    /// The same book without machine recipes for machines this network can't use (no linked machine of that kind),
    /// so a plan never waits for a machine that isn't there. Furnace and crafting recipes are kept.
    /// </summary>
    public RecipeBook WithMachines(ICollection<string> machineIds) =>
        new(all.Where(r => MachineRecipes.MachineOf(r) is not { } m || machineIds.Contains(m)));
}
