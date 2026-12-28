using Coodsz.IgPartySize;

namespace ImprovedGarrisons.CoopCompat.Tests;

// When Improved Garrisons builds on the party size model of a mod loaded before it.
public sealed class IgPartySizeHandBackTests
{
    private const string TaomModel = "TAOM.Features.CulturalFeats.Models.TaomPartySizeModel";

    [Fact]
    public void Plain_Coop_keeps_Improved_Garrisons_as_it_is()
    {
        // Coop adds no party size model, so the model before IG's is the game's own (or none).
        Assert.False(PartySizeHandBackRules.HandsBack(instanceIsIg: true, PartySizeHandBackRules.DefaultModelType));
        Assert.False(PartySizeHandBackRules.HandsBack(instanceIsIg: true, null));
        Assert.False(PartySizeHandBackRules.HandsBack(instanceIsIg: true, ""));
    }

    [Fact]
    public void Another_mods_model_before_Improved_Garrisons_wins()
    {
        Assert.True(PartySizeHandBackRules.HandsBack(instanceIsIg: true, TaomModel));
        Assert.True(PartySizeHandBackRules.HandsBack(instanceIsIg: true, "SomeMod.Models.BiggerPartiesModel"));
    }

    [Fact]
    public void Only_Improved_Garrisons_own_model_is_changed_and_never_into_a_loop()
    {
        // TAOM's own base call reaches the game's model with TAOM's instance; that stays the game's result.
        Assert.False(PartySizeHandBackRules.HandsBack(instanceIsIg: false, TaomModel));
        // A second IG model before IG's would hand back to itself.
        Assert.False(PartySizeHandBackRules.HandsBack(instanceIsIg: true, PartySizeHandBackRules.IgModelType));
    }
}
