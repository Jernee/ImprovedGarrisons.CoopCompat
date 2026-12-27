using CoodszCoopCompat;

namespace ImprovedGarrisons.CoopCompat.Tests;

public sealed class GarrisonRecruitmentSaveTests
{
    [Fact]
    public void Two_settlements_keep_separate_settings_and_new_owners_start_fresh()
    {
        var danustica = new[] { 371, 1, 1, 0, 0, 0, 0, 0 };
        var poros = new[] { 100, 0, 1, 1, 0, 0, 0, 1 };
        var world = new Dictionary<string, string> {
            ["town_ES1"] = GarrisonRecruitmentRules.Encode("player|one", danustica),
            ["town_ES3"] = GarrisonRecruitmentRules.Encode("player_two", poros)
        };
        Assert.Equal(danustica, GarrisonRecruitmentRules.Decode("player|one", world["town_ES1"]));
        Assert.Equal(poros, GarrisonRecruitmentRules.Decode("player_two", world["town_ES3"]));
        Assert.Null(GarrisonRecruitmentRules.Decode("player_two", world["town_ES1"]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("clan|371,1")]
    [InlineData("clan|371,1,2,0,0,0,0,0")]
    [InlineData("clan|-1,1,0,0,0,0,0,0")]
    [InlineData("clan|371,1,0,0,0,0,0,not-a-number")]
    public void Invalid_records_leave_the_existing_garrison_untouched(string record) =>
        Assert.Null(GarrisonRecruitmentRules.Decode("clan", record));

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(1, 1000, true)]
    [InlineData(1, 2500, true)]
    [InlineData(1, -1, false)]
    [InlineData(2, 2, false)]
    [InlineData(2, -1, false)]
    [InlineData(8, 1, true)]
    [InlineData(9, 1, false)]
    public void Only_recognized_recruitment_settings_accept_orders(int field, int value, bool accepted) =>
        Assert.Equal(accepted, GarrisonRecruitmentRules.Valid(field, value));
}
