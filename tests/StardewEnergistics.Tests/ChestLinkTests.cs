using StardewEnergistics.Core.Persistence;
using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Tests;

public class ChestLinkTests
{
    private const string Stone = "(O)390";
    private const string Wood = "(O)388";
    private const string Starfruit = "(O)268";

    [Fact]
    public void New_link_is_plain_storage_that_takes_anything()
    {
        var s = ChestLinkSettingsCodec.Decode(null);
        Assert.Equal(ChestMode.Storage, s.Mode);
        Assert.Empty(s.Filter);
        Assert.True(s.Allows(Stone));
        Assert.False(s.Lists(Stone));
    }

    [Fact]
    public void List_limits_what_is_allowed()
    {
        var s = new ChestLinkSettings(ChestMode.Pull, new[] { new ChestFilterRule(Stone, 0) });
        Assert.True(s.Allows(Stone));
        Assert.False(s.Allows(Wood));
    }

    [Fact]
    public void Mode_button_cycles_through_all_three()
    {
        Assert.Equal(ChestMode.Pull, ChestLinkSettings.Next(ChestMode.Storage));
        Assert.Equal(ChestMode.Push, ChestLinkSettings.Next(ChestMode.Pull));
        Assert.Equal(ChestMode.Storage, ChestLinkSettings.Next(ChestMode.Push));
    }

    [Fact]
    public void Codec_round_trips()
    {
        var s = new ChestLinkSettings(ChestMode.Push, new[] { new ChestFilterRule(Stone, 25), new ChestFilterRule(Wood, 999) });
        var back = ChestLinkSettingsCodec.Decode(ChestLinkSettingsCodec.Encode(s));
        Assert.Equal(ChestMode.Push, back.Mode);
        Assert.Equal(s.Filter, back.Filter);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"Mode\":\"Sideways\"}")]
    [InlineData("{\"Mode\":\"7\"}")]
    public void Bad_data_falls_back_to_storage(string json) =>
        Assert.Equal(ChestMode.Storage, ChestLinkSettingsCodec.Decode(json).Mode);

    [Fact]
    public void Decode_drops_duplicates_and_clamps_amounts()
    {
        var back = ChestLinkSettingsCodec.Decode("{\"Mode\":\"Push\",\"F\":[{\"Id\":\"(O)390\",\"N\":-5},{\"Id\":\"(O)390\",\"N\":3},{\"Id\":\"\",\"N\":1},{\"Id\":\"(O)388\",\"N\":100000}]}");
        Assert.Equal(new[] { new ChestFilterRule(Stone, 0), new ChestFilterRule(Wood, ChestLinkSettings.MaxAmount) }, back.Filter);
    }

    [Fact]
    public void Push_tops_up_to_the_amount()
    {
        var moves = ChestPush.Plan(new ChestFilterRule(Stone, 25), inChest: 10, new[] { (new ItemKey(Stone), 100L) });
        Assert.Equal(new[] { (new ItemKey(Stone), 15) }, moves);
    }

    [Fact]
    public void Push_does_nothing_when_the_chest_has_enough()
    {
        Assert.Empty(ChestPush.Plan(new ChestFilterRule(Stone, 25), inChest: 25, new[] { (new ItemKey(Stone), 100L) }));
        Assert.Empty(ChestPush.Plan(new ChestFilterRule(Stone, 0), inChest: 0, new[] { (new ItemKey(Stone), 100L) }));
    }

    [Fact]
    public void Push_uses_any_quality_best_stocked_first_and_ignores_other_items()
    {
        var stored = new[]
        {
            (new ItemKey(Starfruit, 2), 4L),
            (new ItemKey(Starfruit, 0), 10L),
            (new ItemKey(Wood), 500L),
        };
        var moves = ChestPush.Plan(new ChestFilterRule(Starfruit, 12), 0, stored);
        Assert.Equal(new[] { (new ItemKey(Starfruit, 0), 10), (new ItemKey(Starfruit, 2), 2) }, moves);
    }

    [Fact]
    public void Push_takes_what_there_is_when_storage_runs_short()
    {
        var moves = ChestPush.Plan(new ChestFilterRule(Stone, 50), 0, new[] { (new ItemKey(Stone), 7L) });
        Assert.Equal(new[] { (new ItemKey(Stone), 7) }, moves);
        Assert.Empty(ChestPush.Plan(new ChestFilterRule(Stone, 50), 0, Array.Empty<(ItemKey, long)>()));
    }

    [Fact]
    public void Push_moves_at_most_a_stack_at_a_time()
    {
        var moves = ChestPush.Plan(new ChestFilterRule(Stone, 2500), 0, new[] { (new ItemKey(Stone), 5000L) });
        Assert.Equal(new[] { 999, 999, 502 }, moves.Select(m => m.Count));
    }
}
