namespace ImprovedGarrisons.CoopCompat.Tests;

// Who may change which garrison, and when a town's settings go.
public sealed class OwnerRulesTests
{
    [Fact]
    public void Town_settings_go_only_when_the_town_changes_clan()
    {
        var clanA = new object();
        var clanB = new object();
        Assert.True(ImprovedGarrisonsCoopCompat.OwnerRules.DropsSettings(clanB, clanA));
        Assert.False(ImprovedGarrisonsCoopCompat.OwnerRules.DropsSettings(clanA, clanA));
        Assert.True(ImprovedGarrisonsCoopCompat.OwnerRules.DropsSettings(clanA, null));
        Assert.True(ImprovedGarrisonsCoopCompat.OwnerRules.DropsSettings(null, clanA));
        Assert.False(ImprovedGarrisonsCoopCompat.OwnerRules.DropsSettings(null, null));
    }

    [Fact]
    public void Copy_to_specific_garrisons_is_refused_when_any_target_is_another_clans()
    {
        var mine = new object();
        var theirs = new object();
        var owners = new Dictionary<string, object?> { ["town_A"] = mine, ["castle_B"] = mine, ["town_C"] = theirs, ["town_D"] = null };
        (bool, object?) Lookup(string id) => owners.TryGetValue(id, out var owner) ? (true, owner) : (false, null);

        Assert.Equal(new[] { "town_A", "castle_B" }, ImprovedGarrisonsCoopCompat.OwnerRules.SplitIds("town_A;castle_B;"));
        Assert.Empty(ImprovedGarrisonsCoopCompat.OwnerRules.SplitIds(null));
        Assert.Null(ImprovedGarrisonsCoopCompat.OwnerRules.FirstForeignTarget(new[] { "town_A", "castle_B", "gone" }, Lookup, mine));
        Assert.Equal("town_C", ImprovedGarrisonsCoopCompat.OwnerRules.FirstForeignTarget(ImprovedGarrisonsCoopCompat.OwnerRules.SplitIds("town_A;town_C"), Lookup, mine));
        Assert.Equal("town_D", ImprovedGarrisonsCoopCompat.OwnerRules.FirstForeignTarget(new[] { "town_D" }, Lookup, mine));
    }

    [Fact]
    public void Copy_to_all_becomes_the_requester_clans_own_towns_or_castles()
    {
        var mine = new object();
        var theirs = new object();
        var all = new (string, bool, object?)[]
        {
            ("town_A", false, mine), ("town_B", false, mine), ("town_C", false, theirs),
            ("castle_D", true, mine), ("castle_E", true, theirs), ("castle_F", true, null),
        };
        Assert.Equal(new[] { "town_B" }, ImprovedGarrisonsCoopCompat.OwnerRules.CopyAllTargets(all, "town_A", "towns", mine));
        Assert.Equal(new[] { "castle_D" }, ImprovedGarrisonsCoopCompat.OwnerRules.CopyAllTargets(all, "town_A", "castles", mine));
        Assert.Empty(ImprovedGarrisonsCoopCompat.OwnerRules.CopyAllTargets(all, "castle_D", "castles", mine));
    }
}
