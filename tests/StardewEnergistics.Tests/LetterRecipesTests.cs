using StardewEnergistics.Core.Progression;

namespace StardewEnergistics.Tests;

public class LetterRecipesTests
{
    private static IEnumerable<string> RecipesFor(TierId tier) => tier switch
    {
        TierId.T1Components => new[] { "Press", "Wire" },
        TierId.T2SimpleStorage => new[] { "Core", "Port" },
        TierId.T3Automation => new[] { "MachineLink" },
        _ => Array.Empty<string>(),
    };

    private static IReadOnlyList<string> Owed(TierId[] read, params string[] known) =>
        LetterRecipes.Owed(read, RecipesFor, known.Contains);

    [Fact]
    public void RecipeMovedIntoALetterAlreadyReadIsOwed() =>
        Assert.Equal(new[] { "Port" }, Owed(new[] { TierId.T1Components, TierId.T2SimpleStorage }, "Press", "Wire", "Core"));

    [Fact]
    public void LettersNotReadOweNothing()
    {
        Assert.Empty(Owed(Array.Empty<TierId>()));
        Assert.Empty(Owed(new[] { TierId.T1Components }, "Press", "Wire"));
    }

    [Fact]
    public void NothingOwedWhenAllAreKnown() =>
        Assert.Empty(Owed(new[] { TierId.T2SimpleStorage }, "Core", "Port"));

    [Fact]
    public void SeveralLettersComeInOrder() =>
        Assert.Equal(new[] { "Wire", "Port", "MachineLink" },
            Owed(new[] { TierId.T3Automation, TierId.T2SimpleStorage, TierId.T1Components }, "Press", "Core"));
}
