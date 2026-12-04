using StardewEnergistics.Core.Crafting;
using Xunit;

namespace StardewEnergistics.Tests;

public class CheckoutTimingTests
{
    [Fact]
    public void ClosedCheckoutGoesBackAfterTheDelay()
    {
        var returns = new CheckoutReturns(30);
        returns.Closed(7, now: 100);
        Assert.Empty(returns.TakeDue(129));
        Assert.Equal(new long[] { 7 }, returns.TakeDue(130));
        Assert.Empty(returns.TakeDue(200)); // only once
    }

    [Fact]
    public void ReopeningBeforeTheDelayCancelsTheLateReturn()
    {
        // The bug: close, reopen within half a second, and the late return emptied the new checkout.
        var returns = new CheckoutReturns(30);
        returns.Closed(7, now: 100);
        Assert.True(returns.IsPending(7));
        Assert.True(returns.Opened(7));
        Assert.False(returns.IsPending(7));
        Assert.Empty(returns.TakeDue(1000));
    }

    [Fact]
    public void OtherPlayersReturnsAreKept()
    {
        var returns = new CheckoutReturns(30);
        returns.Closed(7, 100);
        returns.Closed(8, 110);
        returns.Opened(7);
        Assert.Equal(new long[] { 8 }, returns.TakeDue(140));
    }

    [Theory]
    [InlineData(null, 0, 0, false)] // checkout not synced yet, even an empty one
    [InlineData(0, 0, 0, true)]
    [InlineData(3, 12, 5, false)] // host's answer arrived before the items
    [InlineData(12, 12, 5, true)]
    [InlineData(null, 12, 180, true)] // gave up waiting
    public void PageOpensOnceTheCheckoutHasSynced(int? synced, int expected, int waited, bool ready) =>
        Assert.Equal(ready, CheckoutSync.Ready(synced, expected, waited, 180));
}
