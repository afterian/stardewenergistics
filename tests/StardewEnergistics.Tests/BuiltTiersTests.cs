using StardewEnergistics.Core.Progression;

namespace StardewEnergistics.Tests;

public class BuiltTiersTests
{
    [Fact]
    public void ParseSkipsBadEntries() =>
        Assert.Equal(new HashSet<TierId> { TierId.T1Components, TierId.T3Automation }, BuiltTiers.Parse("1, x,3,99,"));

    [Fact]
    public void EmptyIsNothing()
    {
        Assert.Empty(BuiltTiers.Parse(null));
        Assert.Empty(BuiltTiers.Parse(""));
    }

    [Fact]
    public void FormatIsSortedAndUnique() =>
        Assert.Equal("1,2,5", BuiltTiers.Format(new[] { TierId.T5LinkedBuildings, TierId.T1Components, TierId.T2SimpleStorage, TierId.T1Components }));

    [Fact]
    public void WithReturnsNullWhenAlreadyThere()
    {
        Assert.Null(BuiltTiers.With("1,2", TierId.T2SimpleStorage));
        Assert.Equal("1,2,3", BuiltTiers.With("1,2", TierId.T3Automation));
        Assert.Equal("4", BuiltTiers.With(null, TierId.T4Autocrafting));
    }

    [Fact]
    public void EachPlayerHasTheirOwnKey() =>
        Assert.NotEqual(BuiltTiers.KeyFor("k", 1), BuiltTiers.KeyFor("k", 2));

    [Fact]
    public void LegacyFarmWideTiersGoToEveryKnownPlayer()
    {
        var current = new Dictionary<long, string?> { [1] = "1", [2] = null, [3] = "1,2,3" };
        var split = BuiltTiers.SplitLegacy("1,2", current.Keys, id => current[id]);
        Assert.Equal("1,2", split[1]);
        Assert.Equal("1,2", split[2]);
        Assert.False(split.ContainsKey(3)); // already had them: nothing to write
    }

    [Fact]
    public void NoLegacyMeansNothingToWrite() =>
        Assert.Empty(BuiltTiers.SplitLegacy(null, new long[] { 1, 2 }, _ => null));
}
