using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Core.Crafting;

public enum RecipeKind
{
    Craft,
    Furnace,
    Cooking,
    /// <summary>A linked processing machine other than the Furnace (Processor Press, Keg, Cheese Press…); see <see cref="MachineRecipes"/>.</summary>
    Machine,
}

public readonly record struct ItemAmount(ItemKey Item, int Count);

/// <summary>One recipe the planner can use: a crafting recipe, a Furnace or other machine rule, or a cooking recipe.</summary>
public sealed record RecipeDef(string Id, IReadOnlyList<ItemAmount> In, ItemAmount Out, RecipeKind Kind);

/// <summary>
/// Machine recipes keep the machine's qualified ID in the recipe ID ("machine:(BC)24|(O)184"), so saved jobs need
/// no new fields. The first input goes in the machine; the rest are its extras (Coal, Quartz…), taken from storage.
/// </summary>
public static class MachineRecipes
{
    private const string Prefix = "machine:";

    public static string IdFor(string machineId, string inputId) => $"{Prefix}{machineId}|{inputId}";

    /// <summary>The machine a <see cref="RecipeKind.Machine"/> recipe runs in, or null for any other recipe.</summary>
    public static string? MachineOf(RecipeDef r)
    {
        if (r.Kind != RecipeKind.Machine || !r.Id.StartsWith(Prefix, StringComparison.Ordinal))
            return null;
        int bar = r.Id.IndexOf('|', Prefix.Length);
        return bar > Prefix.Length ? r.Id[Prefix.Length..bar] : null;
    }

    /// <summary>True for steps that run in a machine (Furnace or another linked machine) rather than at once.</summary>
    public static bool RunsInMachine(RecipeDef r) => r.Kind is RecipeKind.Furnace or RecipeKind.Machine;
}
