using CoodszCoopCompat;
using Order = CoodszCoopCompat.GarrisonRecruitmentLedger.Order;

namespace ImprovedGarrisons.CoopCompat.Tests;

// The host's rules for recruitment orders, and the test host built on them.
public sealed class GarrisonRecruitmentSyncTests
{
    [Fact]
    public void Duplicate_sequences_are_idempotent_across_ticks()
    {
        Assert.False(GarrisonRecruitmentSync.IsDuplicateSequence(lastSequence: 0, sequence: 1));
        Assert.True(GarrisonRecruitmentSync.IsDuplicateSequence(lastSequence: 3, sequence: 3));
        Assert.True(GarrisonRecruitmentSync.IsDuplicateSequence(lastSequence: 3, sequence: 2));
        Assert.False(GarrisonRecruitmentSync.IsDuplicateSequence(lastSequence: 3, sequence: 4));
        Assert.False(GarrisonRecruitmentSync.IsDuplicateSequence(lastSequence: 3, sequence: 0));
    }

    [Fact]
    public void An_older_order_arriving_late_does_not_replace_the_newer_one_waiting()
    {
        Assert.True(GarrisonRecruitmentSync.KeepsWaitingOrder(waitingSequence: 5, incomingSequence: 4));
        Assert.False(GarrisonRecruitmentSync.KeepsWaitingOrder(waitingSequence: 5, incomingSequence: 5));
        Assert.False(GarrisonRecruitmentSync.KeepsWaitingOrder(waitingSequence: 5, incomingSequence: 6));
        Assert.False(GarrisonRecruitmentSync.KeepsWaitingOrder(waitingSequence: 5, incomingSequence: 0));
    }

    [Fact]
    public void A_change_applies_only_while_the_host_still_has_the_starting_value()
    {
        var row = new[] { 336, 1, 1, 1, 0, 0, 0, 1 };
        Assert.True(GarrisonRecruitmentSync.Applies(row, field: 1, expected: 336, duplicate: false));
        Assert.False(GarrisonRecruitmentSync.Applies(row, field: 1, expected: 100, duplicate: false));
        Assert.False(GarrisonRecruitmentSync.Applies(row, field: 1, expected: 336, duplicate: true));
        Assert.False(GarrisonRecruitmentSync.Applies(row, field: 0, expected: 0, duplicate: false));
        Assert.False(GarrisonRecruitmentSync.Applies(row, field: 9, expected: 0, duplicate: false));
    }

    [Theory]
    [InlineData(0, 2500, 0, true)]
    [InlineData(2500, 2500, 0, true)]
    [InlineData(2501, 2500, 0, false)]
    [InlineData(int.MaxValue, 2500, 0, false)]
    [InlineData(5000, 2500, 5000, true)]
    [InlineData(5001, 2500, 5000, false)]
    [InlineData(int.MaxValue, 2500, int.MaxValue, false)]
    public void A_new_limit_is_taken_up_to_what_the_panel_can_set_or_the_host_showed(int value, int bound, int shown, bool taken) =>
        Assert.Equal(taken, GarrisonRecruitmentSync.TakesLimit(value, bound, shown));

    [Fact]
    public void A_limit_the_host_does_not_take_is_dropped_and_the_panel_shows_the_hosts_value_again()
    {
        var game = new RecruitmentGame();
        game.Host.LimitBound = 350;
        game.Round();
        game.Player.Edit("A", 1, 2000);
        game.Settle("A");
        Assert.Equal(336, game.Host.Row("A")[0]);
        Assert.Equal(336, game.Player.Row("A")[0]);
        Assert.Equal(1, game.Player.Dropped);
        Assert.Single(game.Player.Changes());
    }

    [Fact]
    public void A_higher_limit_already_on_the_fief_stays_when_another_setting_changes()
    {
        var game = new RecruitmentGame();
        game.Host.LimitBound = 350;
        game.Host.Set("A", 5000, 1, 1, 1, 0, 0, 0, 1);
        game.Round();
        game.Player.Edit("A", 2, 0);
        game.Settle("A");
        Assert.Equal(new[] { 5000, 0 }, game.Host.Row("A").Take(2));
        Assert.Equal(new[] { 5000, 0 }, game.Player.Row("A").Take(2));
    }

    [Fact]
    public void A_late_copy_of_a_change_cannot_undo_a_clanmate_who_set_the_value_back()
    {
        var game = new RecruitmentGame();
        var change = new Order("A", sequence: 2, field: 2, expected: 0, value: 1);
        game.Host.Set("A", 336, 0, 1, 1, 0, 0, 0, 1);
        game.Serve(new[] { change });
        Assert.Equal(1, game.Host.Row("A")[1]);
        game.Mate("A", 2, 0);
        // The same order again, for example a retry that was already on the wire.
        var answers = game.Serve(new[] { change });
        Assert.Equal(0, game.Host.Row("A")[1]);
        Assert.Equal(0, Assert.Single(answers).Values[1]);
    }

    [Fact]
    public void A_stale_starting_value_is_refused_and_answered_with_the_hosts_row()
    {
        var game = new RecruitmentGame();
        game.Mate("A", 1, 400);
        var answers = game.Serve(new[] { new Order("A", sequence: 3, field: 1, expected: 336, value: 371) });
        Assert.Equal(400, game.Host.Row("A")[0]);
        Assert.Equal(400, Assert.Single(answers).Values[0]);
    }

    [Fact]
    public void A_question_sent_after_a_change_makes_the_host_ignore_that_change_from_then_on()
    {
        var game = new RecruitmentGame();
        var change = new Order("A", sequence: 4, field: 1, expected: 336, value: 371);
        // The question overtakes nothing on an ordered link, but both can wait for the same tick.
        game.Host.Receive(RecruitmentGame.PlayerPeer, change);
        game.Serve(new[] { new Order("A", sequence: 5, field: 0, expected: 0, value: 0) });
        Assert.Equal(336, game.Host.Row("A")[0]);
        game.Serve(new[] { change });
        Assert.Equal(336, game.Host.Row("A")[0]);
    }

    [Fact]
    public void A_saved_record_with_a_limit_above_a_thousand_is_read_back()
    {
        var row = new[] { 2500, 1, 0, 1, 0, 0, 0, 1 };
        Assert.Equal(row, GarrisonRecruitmentRules.Decode("clan", GarrisonRecruitmentRules.Encode("clan", row)));
    }

    private static T RoundTrip<T>(T message)
    {
        using var stream = new MemoryStream();
        ProtoBuf.Serializer.Serialize(stream, message);
        stream.Position = 0;
        return ProtoBuf.Serializer.Deserialize<T>(stream);
    }

    [Fact]
    public void A_change_order_keeps_every_field_on_the_wire()
    {
        var order = RoundTrip(new GarrisonRecruitmentOrder {
            TownId = "town_ES1", Field = 1, Expected = 336, Value = 371, Sequence = 7
        });
        Assert.Equal(("town_ES1", 1, 336, 371, 7),
            (order.TownId, order.Field, order.Expected, order.Value, order.Sequence));
    }

    [Fact]
    public void A_question_stays_a_question_on_the_wire()
    {
        var order = RoundTrip(new GarrisonRecruitmentOrder { TownId = "town_ES2", Sequence = 3 });
        Assert.Equal(("town_ES2", 0, 0, 0, 3),
            (order.TownId, order.Field, order.Expected, order.Value, order.Sequence));
    }

    [Fact]
    public void An_answer_keeps_its_fief_sequence_and_all_eight_values_on_the_wire()
    {
        var state = RoundTrip(new GarrisonRecruitmentState {
            TownId = "town_ES1", Sequence = 9, Values = new[] { 371, 0, 1, 1, 0, 1, 0, 1 }
        });
        Assert.Equal(("town_ES1", 9), (state.TownId, state.Sequence));
        Assert.Equal(new[] { 371, 0, 1, 1, 0, 1, 0, 1 }, state.Values);
    }

    [Fact]
    public void An_answer_with_no_values_arrives_without_eight_values_so_the_client_ignores_it()
    {
        var state = RoundTrip(new GarrisonRecruitmentState { TownId = "town_ES1", Sequence = 2, Values = Array.Empty<int>() });
        Assert.Equal(("town_ES1", 2), (state.TownId, state.Sequence));
        // The client only takes an answer with exactly eight values.
        Assert.NotEqual(GarrisonRecruitmentRules.Names.Length, state.Values?.Length ?? -1);
    }

    [Fact]
    public void Orders_for_two_fiefs_from_one_player_are_both_handled_in_one_tick()
    {
        var game = new RecruitmentGame();
        var answers = game.Serve(new[] {
            new Order("A", sequence: 1, field: 1, expected: 336, value: 420),
            new Order("B", sequence: 2, field: 1, expected: 270, value: 278)
        });
        Assert.Equal(2, answers.Count);
        Assert.Equal(420, game.Host.Row("A")[0]);
        Assert.Equal(278, game.Host.Row("B")[0]);
    }
}
