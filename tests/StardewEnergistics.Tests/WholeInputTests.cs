using StardewEnergistics.Core.Machines;
using StardewEnergistics.Core.Storage;
using Xunit;

namespace StardewEnergistics.Tests;

/// <summary>Machine Links feeding whole items (flavoured Wine into a Cask): how many may be used.</summary>
public class WholeInputTests
{
    private static LinkSettings Wine(long keep) => new(
        new[] { new InputRule(new ItemKey("(O)348")) },
        keep > 0 ? new[] { new KeepBackRule(new ItemKey("(O)348"), keep) } : System.Array.Empty<KeepBackRule>(),
        OutputMode.ToStorage, Schedule.AlwaysOn, true);

    [Fact]
    public void AllWholeItemsAreUsableWithNoKeepBack() => Assert.Equal(3, InputSelector.UsableWhole(Wine(0), "(O)348", 0, 3));

    [Fact]
    public void KeepBackCountsEveryFlavour() => Assert.Equal(2, InputSelector.UsableWhole(Wine(1), "(O)348", 0, 3));

    [Fact]
    public void PlainStockCoversKeepBackFirst() => Assert.Equal(3, InputSelector.UsableWhole(Wine(2), "(O)348", 5, 3));

    [Fact]
    public void NeverBelowZero() => Assert.Equal(0, InputSelector.UsableWhole(Wine(10), "(O)348", 1, 3));

    [Fact]
    public void KeepBackOfOtherItemsDoesNotCount() => Assert.Equal(3, InputSelector.UsableWhole(Wine(5), "(O)344", 0, 3));
}
