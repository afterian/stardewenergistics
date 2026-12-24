using System.Collections.Generic;
using System.Linq;
using StardewEnergistics.Content;
using StardewEnergistics.Core.Crafting;
using StardewEnergistics.Core.Storage;
using StardewEnergistics.Storage;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Machines;

namespace StardewEnergistics.Crafting;

/// <summary>
/// Builds the planner's <see cref="RecipeBook"/> from the crafting recipes any player on the farm knows,
/// plus the Furnace's smelting rules and other machines' simple rules from Data/Machines.
/// Left out: recipes with category ingredients (e.g. "any egg"), big craftable or non-stackable ingredients,
/// and anything involving storage disks (their contents live outside the item).
/// </summary>
internal static class RecipeSource
{
    public const string FurnaceId = "(BC)" + VanillaIds.FurnaceBig;

    /// <summary>Names of the crafting (or cooking) recipes any player on the farm knows.</summary>
    public static HashSet<string> KnownNames(bool cooking)
    {
        var known = new HashSet<string>();
        foreach (var farmer in Game1.getAllFarmers())
            foreach (string name in (cooking ? farmer.cookingRecipes : farmer.craftingRecipes).Keys)
                known.Add(name);
        return known;
    }

    /// <param name="known">Crafting recipes to include (<see cref="KnownNames"/>).</param>
    /// <param name="dishes">Cooking recipes to include (Advanced Crafting Rack), or null for none.</param>
    public static RecipeBook Build(IMonitor? monitor, IReadOnlyCollection<string> known, IReadOnlyCollection<string>? dishes)
    {
        var recipes = new List<RecipeDef>();
        foreach (string name in known.OrderBy(n => n))
        {
            if (!CraftingRecipe.craftingRecipes.ContainsKey(name))
                continue;
            try
            {
                if (FromCrafting(new CraftingRecipe(name, false)) is { } def)
                    recipes.Add(def);
            }
            catch (System.Exception e)
            {
                monitor?.Log($"Skipped recipe {name} for autocrafting: {e.Message}", LogLevel.Trace);
            }
        }
        recipes.AddRange(FurnaceRules());
        recipes.AddRange(MachineRules());

        if (dishes != null)
        {
            foreach (string name in dishes.OrderBy(n => n))
            {
                if (!CraftingRecipe.cookingRecipes.ContainsKey(name))
                    continue;
                try
                {
                    if (FromCrafting(new CraftingRecipe(name, true)) is { } def)
                        recipes.Add(def with { Kind = RecipeKind.Cooking, Id = "cook:" + name });
                }
                catch (System.Exception e)
                {
                    monitor?.Log($"Skipped cooking recipe {name} for autocrafting: {e.Message}", LogLevel.Trace);
                }
            }
        }
        return new RecipeBook(recipes);
    }

    private static string? Qualify(string id) => ItemRegistry.IsQualifiedItemId(id) ? id : ItemRegistry.QualifyItemId(id);

    private static RecipeDef? FromCrafting(CraftingRecipe r)
    {
        if (r.itemToProduce == null || r.itemToProduce.Count == 0)
            return null;
        string raw = r.itemToProduce[0];
        string? output = ItemRegistry.IsQualifiedItemId(raw) ? raw : (r.bigCraftable ? "(BC)" : "(O)") + raw;
        if (output == null || DiskTierOf(output) || !ItemRegistry.Exists(output))
            return null;

        var inputs = new List<ItemAmount>();
        foreach (var (id, count) in r.recipeList)
        {
            if (id.StartsWith("-"))
                return null; // category ingredient
            string? q = Qualify(id);
            if (q == null || DiskTierOf(q) || !IsStackable(q))
                return null;
            inputs.Add(new ItemAmount(new ItemKey(q), count));
        }
        if (inputs.Count == 0)
            return null;
        return new RecipeDef(r.name, inputs, new ItemAmount(new ItemKey(output), System.Math.Max(1, r.numberProducedPerCraft)), RecipeKind.Craft);
    }

    /// <summary>Simple Furnace rules: one required item and count in, one fixed item out, plus its extra (Coal).</summary>
    public static IEnumerable<RecipeDef> FurnaceRules()
    {
        if (!DataLoader.Machines(Game1.content).TryGetValue(FurnaceId, out MachineData? data))
            return Enumerable.Empty<RecipeDef>();
        return SimpleRules(FurnaceId, data, RecipeKind.Furnace);
    }

    /// <summary>
    /// Every other machine's simple rules (Processor Press, Keg, Cheese Press, Loom, Charcoal Kiln…): one required item
    /// in, one fixed plain item out. Rules by tag or category (fruit into wine), flavoured or random output, and casks
    /// or incubators are left out. Autocraft only uses them where the network has that machine linked.
    /// </summary>
    public static IEnumerable<RecipeDef> MachineRules()
    {
        foreach (var (id, data) in DataLoader.Machines(Game1.content))
        {
            if (id == FurnaceId || !id.StartsWith("(BC)") || data.IsIncubator || id == "(BC)" + VanillaIds.CaskBig)
                continue;
            List<RecipeDef> rules;
            try
            {
                rules = SimpleRules(id, data, RecipeKind.Machine).ToList();
            }
            catch (System.Exception)
            {
                continue; // odd data from another mod: leave that machine out
            }
            foreach (var r in rules)
                yield return r;
        }
    }

    private static IEnumerable<RecipeDef> SimpleRules(string machineId, MachineData data, RecipeKind kind)
    {
        if (data.OutputRules == null)
            yield break;
        bool press = machineId == "(BC)" + Ids.ProcessorPress;

        var extras = (data.AdditionalConsumedItems ?? new())
            .Select(e => Qualify(e.ItemId) is { } q ? new ItemAmount(new ItemKey(q), e.RequiredCount) : (ItemAmount?)null)
            .Where(e => e != null).Select(e => e!.Value).ToList();

        foreach (var rule in data.OutputRules)
        {
            if (rule.OutputItem == null || rule.OutputItem.Count != 1)
                continue; // several outputs means a choice or chance (e.g. the Recycling Machine)
            var output = rule.OutputItem[0];
            if (output?.ItemId == null || !string.IsNullOrEmpty(output.Condition) || output.RandomItemId?.Count > 0
                || output.PreserveId != null || output.CopyColor || (output.OutputMethod != null && !press)
                || Qualify(output.ItemId) is not { } outId || !IsStackable(outId))
                continue;
            int outCount = System.Math.Max(1, output.MinStack);
            foreach (var trigger in rule.Triggers ?? new())
            {
                if (!trigger.Trigger.HasFlag(MachineOutputTrigger.ItemPlacedInMachine) || trigger.RequiredItemId == null
                    || (trigger.RequiredTags?.Count ?? 0) > 0 || !string.IsNullOrEmpty(trigger.Condition))
                    continue;
                if (Qualify(trigger.RequiredItemId) is not { } inId || inId == outId || !IsStackable(inId))
                    continue;
                var inputs = new List<ItemAmount> { new(new ItemKey(inId), System.Math.Max(1, trigger.RequiredCount)) };
                inputs.AddRange(extras);
                if (press && ProcessorPressOutput.ExtrasByBar.TryGetValue(inId, out var parts))
                    inputs.AddRange(parts.Select(p => new ItemAmount(new ItemKey(p.Id), p.Count)));
                string recipeId = kind == RecipeKind.Furnace ? $"furnace:{inId}" : MachineRecipes.IdFor(machineId, inId);
                yield return new RecipeDef(recipeId, inputs, new ItemAmount(new ItemKey(outId), outCount), kind);
            }
        }
    }

    /// <summary>The ingredient that goes in the machine (the extras come from storage on their own).</summary>
    public static ItemAmount MainInput(RecipeDef r) => r.In[0];

    private static bool DiskTierOf(string qualifiedId) => DiskStore.IsDisk(ItemRegistry.Create(qualifiedId, allowNull: true));

    private static readonly Dictionary<string, bool> stackable = new();

    /// <summary>Whether the item can be counted in network storage (plain stackable object).</summary>
    public static bool IsStackable(string qualifiedId)
    {
        if (!stackable.TryGetValue(qualifiedId, out bool ok))
        {
            var item = ItemRegistry.Create(qualifiedId, allowNull: true);
            stackable[qualifiedId] = ok = item != null && StardewItemKeys.TryGetKey(item, out _);
        }
        return ok;
    }

    /// <summary>
    /// Items that are an ingredient of a recipe this farmer knows (by item ID or category): crafting recipes, or
    /// with <paramref name="cooking"/> the cooking recipes (the kitchen).
    /// </summary>
    public static System.Func<ItemKey, bool> IngredientFilter(Farmer farmer, IMonitor? monitor = null, bool cooking = false)
    {
        var ids = new HashSet<string>();
        var categories = new HashSet<int>();
        var known = cooking ? farmer.cookingRecipes.Keys : farmer.craftingRecipes.Keys;
        var data = cooking ? CraftingRecipe.cookingRecipes : CraftingRecipe.craftingRecipes;
        foreach (string name in known)
        {
            if (!data.ContainsKey(name))
                continue;
            try
            {
                foreach (string ingredient in new CraftingRecipe(name, cooking).recipeList.Keys)
                {
                    if (int.TryParse(ingredient, out int n) && n < 0)
                        categories.Add(n);
                    else
                        ids.Add(ItemRegistry.QualifyItemId(ingredient) ?? ingredient);
                }
            }
            catch (System.Exception e)
            {
                monitor?.Log($"Checkout skipped recipe {name}: {e.Message}", LogLevel.Trace);
            }
        }
        return key => ids.Contains(key.QualifiedId)
            || categories.Count > 0 && ItemRegistry.GetData(key.QualifiedId) is { } data && categories.Contains(data.Category);
    }
}
