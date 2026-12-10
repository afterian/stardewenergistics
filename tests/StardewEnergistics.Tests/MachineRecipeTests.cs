using StardewEnergistics.Core.Crafting;
using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;
using Xunit;

namespace StardewEnergistics.Tests;

/// <summary>Autocraft steps that run in linked machines other than the Furnace (Processor Press, Keg…).</summary>
public class MachineRecipeTests
{
    private const string Press = "(BC)afterian.StardewEnergistics_ProcessorPress";
    private const string Keg = "(BC)12";
    private static ItemKey K(string id) => new("(O)" + id);
    private static ItemAmount A(string id, int n) => new(K(id), n);

    private sealed class Stock : IStockView
    {
        private readonly Dictionary<ItemKey, long> items = new();
        public Stock Add(string id, long n) { items[K(id)] = n; return this; }
        public long Count(ItemKey k) => items.GetValueOrDefault(k);
        public IEnumerable<(ItemKey Key, long Count)> All() => items.Select(kv => (kv.Key, kv.Value));
    }

    // Copper Processor = Copper Bar + Quartz in the Processor Press; a wire recipe needs it.
    private static readonly RecipeDef Processor = new(MachineRecipes.IdFor(Press, "(O)334"), new[] { A("334", 1), A("80", 1) }, A("cp", 1), RecipeKind.Machine);
    private static readonly RecipeDef Beer = new(MachineRecipes.IdFor(Keg, "(O)262"), new[] { A("262", 1) }, A("346", 1), RecipeKind.Machine);
    private static readonly RecipeDef Wire = new("Wire", new[] { A("cp", 1), A("334", 1) }, A("w", 5), RecipeKind.Craft);

    [Fact]
    public void MachineIsReadFromTheId()
    {
        Assert.Equal(Press, MachineRecipes.MachineOf(Processor));
        Assert.Equal(Keg, MachineRecipes.MachineOf(Beer));
        Assert.Null(MachineRecipes.MachineOf(Wire));
        Assert.Null(MachineRecipes.MachineOf(new RecipeDef("furnace:(O)378", new[] { A("378", 5) }, A("334", 1), RecipeKind.Furnace)));
        Assert.True(MachineRecipes.RunsInMachine(Processor));
        Assert.False(MachineRecipes.RunsInMachine(Wire));
    }

    [Fact]
    public void PlannerMakesProcessorsInThePress()
    {
        var book = new RecipeBook(new[] { Processor, Wire });
        var plan = new CraftPlanner().Plan(K("w"), 10, book, new Stock().Add("334", 10).Add("80", 5));
        Assert.True(plan.CanRun);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal(RecipeKind.Machine, plan.Steps[0].Recipe.Kind);
        Assert.Equal(2, plan.Steps[0].Times);
    }

    [Fact]
    public void BookLeavesOutMachinesTheNetworkLacks()
    {
        var book = new RecipeBook(new[] { Processor, Beer, Wire });
        var onlyPress = book.WithMachines(new HashSet<string> { Press });
        Assert.Single(onlyPress.Making(K("cp")));
        Assert.Empty(onlyPress.Making(K("346")));
        Assert.Single(onlyPress.Making(K("w")));

        var none = book.WithMachines(new HashSet<string>());
        var plan = new CraftPlanner().Plan(K("w"), 5, none, new Stock().Add("334", 10).Add("80", 5));
        Assert.False(plan.CanRun);
    }

    [Fact]
    public void MachineStepsSurviveSaving()
    {
        var q = new JobQueue();
        var plan = new CraftPlanner().Plan(K("w"), 5, new RecipeBook(new[] { Processor, Wire }), new Stock().Add("334", 10).Add("80", 5));
        q.Add(new ItemAmount(K("w"), 5), plan);
        var back = JobQueueCodec.Decode(JobQueueCodec.Encode(q));
        var step = back.Jobs.Single().Steps[0].Recipe;
        Assert.Equal(RecipeKind.Machine, step.Kind);
        Assert.Equal(Press, MachineRecipes.MachineOf(step));
    }
}
