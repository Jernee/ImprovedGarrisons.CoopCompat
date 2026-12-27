using CoodszCoopCompat;
using Order = CoodszCoopCompat.GarrisonRecruitmentLedger.Order;

namespace ImprovedGarrisons.CoopCompat.Tests;

// The player's side of the Improved Garrisons recruitment sync, played against the host's rules.
// Fief A starts on the host at limit 336 with regional recruitment on, fief B at 270 with it off.
public sealed class GarrisonRecruitmentLedgerTests
{
    private static readonly int[] HostA = { 336, 1, 1, 1, 0, 0, 0, 1 };

    private static (int Expected, int Value)[] Limits(RecruitmentGame game, string town = "A") =>
        game.Player.Changes().Where(o => o.TownId == town && o.Field == 1)
            .GroupBy(o => o.Sequence).Select(g => (g.First().Expected, g.First().Value)).ToArray();

    private static RecruitmentGame Opened()
    {
        var game = new RecruitmentGame();
        game.Round();
        return game;
    }

    // ---- Opening a fief ----

    [Fact]
    public void Opening_a_fief_shows_the_host_values_instead_of_what_this_PC_had()
    {
        var game = new RecruitmentGame();
        game.Player.Leftover("A", 1, 371);
        game.Round();
        Assert.Equal(HostA, game.Player.Row("A"));
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(HostA, game.Host.Row("A"));
    }

    [Fact]
    public void The_fief_on_screen_is_asked_again_every_five_seconds()
    {
        var game = Opened();
        int before = game.Player.Sent.Count;
        for (int second = 0; second < 20; second++) game.Round(1f);
        var asked = game.Player.Sent.Skip(before).ToArray();
        Assert.Equal(4, asked.Length);
        Assert.All(asked, o => Assert.Equal(0, o.Field));
    }

    [Fact]
    public void A_clanmates_change_shows_up_at_the_next_question()
    {
        var game = Opened();
        game.Mate("A", 1, 400);
        game.Mate("A", 2, 0);
        for (int second = 0; second < 6; second++) game.Round(1f);
        Assert.Equal(400, game.Player.Row("A")[0]);
        Assert.Equal(0, game.Player.Row("A")[1]);
        Assert.Empty(game.Player.Changes());
    }

    [Fact]
    public void Coming_back_to_a_fief_asks_the_host_right_away_and_takes_a_clanmates_value()
    {
        var game = Opened();
        game.Player.Active = "B";
        game.Round();
        game.Mate("A", 1, 400);
        game.Player.Active = "A";
        var asked = Assert.Single(game.Tick());
        Assert.Equal(("A", 0), (asked.TownId, asked.Field));
        game.Answer(game.Serve(new[] { asked }));
        Assert.Equal(400, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(400, game.Host.Row("A")[0]);
    }

    [Fact]
    public void A_closed_panel_on_the_map_sends_nothing()
    {
        var game = new RecruitmentGame();
        game.Player.Active = null;
        for (int second = 0; second < 30; second++) game.Round(1f);
        Assert.Empty(game.Player.Sent);

        game.Player.Active = "A";
        game.Round();
        game.Player.Active = null;
        int before = game.Player.Sent.Count;
        for (int second = 0; second < 30; second++) game.Round(1f);
        Assert.Equal(before, game.Player.Sent.Count);
    }

    // ---- One edit ----

    [Fact]
    public void An_edit_reaches_the_host_and_stays()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Round();
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(new[] { (336, 371) }, Limits(game));
        Assert.Equal(371, game.Host.Row("A")[0]);
    }

    [Fact]
    public void An_answer_that_changes_nothing_on_the_row_does_not_redraw_the_panel()
    {
        var game = Opened();
        Assert.Equal(1, game.Player.Paints);
        game.Player.Edit("A", 1, 371);
        game.Round();
        for (int second = 0; second < 12; second++) game.Round(1f);
        Assert.Equal(1, game.Player.Paints);
    }

    [Fact]
    public void An_edit_made_before_the_host_first_answers_is_kept_and_sent_from_the_hosts_value()
    {
        var game = new RecruitmentGame();
        game.Player.Edit("A", 1, 310);
        game.Round();
        Assert.Equal(310, game.Player.Row("A")[0]);
        // Everything the player did not touch comes from the host.
        Assert.Equal(HostA.Skip(1), game.Player.Row("A").Skip(1));
        game.Round();
        Assert.Equal(310, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 310) }, Limits(game));
    }

    [Fact]
    public void An_edit_made_while_the_first_question_is_on_the_wire_is_kept()
    {
        var game = new RecruitmentGame();
        var asked = game.Tick();
        game.Player.Edit("A", 1, 371);
        game.Answer(game.Serve(asked));
        Assert.Equal(371, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void Putting_a_setting_back_before_the_host_answers_sends_nothing()
    {
        var game = new RecruitmentGame();
        game.Player.Edit("A", 1, 310);
        game.Player.Edit("A", 1, 100);
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(HostA, game.Player.Row("A"));
    }

    [Fact]
    public void Putting_a_setting_back_sends_nothing()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Player.Edit("A", 1, 336);
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(HostA, game.Host.Row("A"));
    }

    [Fact]
    public void Two_settings_changed_together_both_land()
    {
        var game = Opened();
        game.Player.Edit("A", 2, 0);
        game.Player.Edit("A", 3, 0);
        game.Settle("A");
        Assert.Equal(new[] { 336, 0, 0 }, game.Host.Row("A").Take(3));
        Assert.Equal(new[] { 336, 0, 0 }, game.Player.Row("A").Take(3));
        Assert.Equal(2, game.Player.Changes().Length);
    }

    // ---- Dragging again while a change is on the wire ----

    [Fact]
    public void A_second_drag_while_the_first_is_on_the_wire_goes_out_after_it_lands()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 300);
        var first = game.Tick();
        game.Player.Edit("A", 1, 410);
        game.Answer(game.Serve(first));
        Assert.Equal(300, game.Host.Row("A")[0]);
        // The panel keeps the newer drag while the first one is confirmed.
        Assert.Equal(410, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(410, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 300), (300, 410) }, Limits(game));
    }

    [Fact]
    public void Edits_before_the_first_answer_then_a_drag_on_the_wire_never_send_the_old_host_value()
    {
        // The run the random test found on the earlier build: the client sent 300 back to 270
        // by itself and the player's 410 was lost.
        var game = new RecruitmentGame();
        game.Player.Active = "B";
        game.Player.Edit("B", 1, 410);
        var asked = game.Tick();
        game.Player.Edit("B", 1, 336);
        game.Player.Edit("B", 1, 300);
        game.Answer(game.Serve(asked));
        var first = game.Tick();
        game.Player.Edit("B", 1, 410);
        for (int i = 0; i < 3; i++) first.AddRange(game.Tick(3.1f));
        game.Answer(game.Serve(first));
        game.Player.Edit("B", 2, 1);
        game.Settle("B");
        Assert.Equal(410, game.Host.Row("B")[0]);
        Assert.Equal(410, game.Player.Row("B")[0]);
        Assert.Equal(1, game.Host.Row("B")[1]);
        Assert.Equal(new[] { (270, 300), (300, 410) }, Limits(game, "B"));
    }

    [Fact]
    public void A_third_drag_goes_out_from_the_second()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var first = game.Tick();
        game.Player.Edit("A", 1, 390);
        game.Answer(game.Serve(first));
        var second = game.Tick();
        game.Player.Edit("A", 1, 410);
        game.Answer(game.Serve(second));
        game.Settle("A");
        Assert.Equal(410, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371), (371, 390), (390, 410) }, Limits(game));
    }

    [Fact]
    public void Taking_back_a_second_drag_leaves_the_value_already_on_the_wire()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var first = game.Tick();
        game.Player.Edit("A", 1, 390);
        game.Player.Edit("A", 1, 371);
        game.Answer(game.Serve(first));
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void Dragging_back_to_the_start_while_the_change_is_on_the_wire_undoes_it_on_the_host()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var first = game.Tick();
        game.Player.Edit("A", 1, 336);
        game.Answer(game.Serve(first));
        game.Settle("A");
        Assert.Equal(336, game.Host.Row("A")[0]);
        Assert.Equal(336, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (336, 371), (371, 336) }, Limits(game));
    }

    // ---- A clanmate changes the same fief ----

    [Fact]
    public void A_clanmates_change_seen_before_the_edit_is_sent_drops_the_edit()
    {
        var game = Opened();
        var asked = game.Tick(5.1f);
        Assert.Equal(0, Assert.Single(asked).Field);
        game.Player.Edit("A", 1, 371);
        game.Mate("A", 1, 400);
        game.Answer(game.Serve(asked));
        Assert.Equal(400, game.Player.Row("A")[0]);
        Assert.Equal(1, game.Player.Dropped);
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(400, game.Host.Row("A")[0]);
    }

    [Fact]
    public void A_change_the_host_refuses_is_dropped_with_any_drag_made_on_top_of_it()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 1, 400);
        game.Player.Edit("A", 1, 390);
        game.Answer(game.Serve(change));
        Assert.Equal(400, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(400, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void A_refused_change_stays_dropped_when_the_clanmate_then_picks_the_same_value()
    {
        // The player's 371 never reached the host's row. A 390 dragged on top of it is not
        // sent just because a clanmate later chose 371 too.
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 1, 400);
        var refused = game.Serve(change);
        game.Player.Edit("A", 1, 390);
        game.Mate("A", 1, 371);
        game.Answer(refused);
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void An_edit_made_after_seeing_the_clanmates_value_is_sent_from_that_value()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 1, 400);
        game.Answer(game.Serve(change));
        game.Player.Edit("A", 1, 371);
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371), (400, 371) }, Limits(game));
    }

    [Fact]
    public void An_edit_made_on_a_clanmates_value_loses_when_the_clanmate_moves_it_again()
    {
        var game = Opened();
        game.Mate("A", 1, 400);
        for (int second = 0; second < 6; second++) game.Round(1f);
        Assert.Equal(400, game.Player.Row("A")[0]);
        game.Player.Edit("A", 1, 390);
        game.Mate("A", 1, 371);
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (400, 390) }, Limits(game));
    }

    [Fact]
    public void The_answer_to_a_change_keeps_a_clanmates_other_setting()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 2, 0);
        game.Answer(game.Serve(change));
        Assert.Equal(new[] { 371, 0 }, game.Player.Row("A").Take(2));
        game.Settle("A");
        Assert.Equal(new[] { 371, 0 }, game.Host.Row("A").Take(2));
        Assert.DoesNotContain(game.Player.Changes(), o => o.Field == 2);
    }

    [Fact]
    public void A_refused_change_also_keeps_a_clanmates_other_setting()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 1, 400);
        game.Mate("A", 2, 0);
        game.Answer(game.Serve(change));
        Assert.Equal(new[] { 400, 0 }, game.Player.Row("A").Take(2));
        game.Settle("A");
        Assert.Equal(new[] { 400, 0 }, game.Host.Row("A").Take(2));
        Assert.DoesNotContain(game.Player.Changes(), o => o.Field == 2);
    }

    [Fact]
    public void An_older_answer_does_not_touch_a_change_still_on_the_wire()
    {
        var game = Opened();
        var asked = Assert.Single(game.Tick(5.1f));
        game.Player.Edit("A", 1, 371);
        // The question goes out a second time with the same number. The host answers both.
        var again = Assert.Single(game.Tick(3.1f));
        Assert.Equal(asked.Sequence, again.Sequence);
        var early = game.Serve(new[] { asked });
        var late = game.Serve(new[] { again });
        game.Answer(early);
        var change = Assert.Single(game.Tick());
        Assert.Equal((1, 336, 371), (change.Field, change.Expected, change.Value));
        game.Answer(late);
        Assert.Equal(371, game.Player.Row("A")[0]);
        Assert.Equal(0, game.Player.Dropped);
        // The player still waits for the change's own answer and sends it again on time.
        Assert.Empty(game.Tick());
        var copy = Assert.Single(game.Tick(3.1f));
        Assert.Equal((change.Sequence, 1), (copy.Sequence, copy.Field));
        game.Answer(game.Serve(new[] { change }));
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
    }

    // ---- No answer from the host ----

    private static List<Order> WaitOutTheChange(RecruitmentGame game)
    {
        // Five more copies of the change, then a question about the fief.
        var sent = new List<Order>();
        for (int i = 0; i < 6; i++) sent.AddRange(game.Tick(3.1f));
        Assert.Equal(6, sent.Count);
        Assert.All(sent.Take(5), o => Assert.Equal(1, o.Field));
        Assert.Equal(0, sent[5].Field);
        return sent;
    }

    [Fact]
    public void A_change_that_never_reached_the_host_is_sent_again()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var sent = game.Tick();
        sent.AddRange(WaitOutTheChange(game));
        // The host was busy and gets everything in one tick. The question is the newest order
        // for the fief, so the copies of the change before it are never applied.
        game.Answer(game.Serve(sent));
        Assert.Equal(336, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371), (336, 371) }, Limits(game));
    }

    [Fact]
    public void A_change_that_landed_without_an_answer_keeps_a_later_drag()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var answers = game.Serve(game.Tick());
        Assert.Equal(371, game.Host.Row("A")[0]);
        var sent = WaitOutTheChange(game);
        game.Player.Edit("A", 1, 390);
        // Every copy and the question are answered one by one, and all answers arrive together.
        foreach (var order in sent) answers.AddRange(game.Serve(new[] { order }));
        Assert.Equal(7, answers.Count);
        game.Answer(answers);
        Assert.Equal(390, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(390, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371), (371, 390) }, Limits(game));
    }

    [Fact]
    public void A_change_that_landed_without_an_answer_keeps_a_later_drag_and_a_toggle()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Serve(game.Tick());
        game.Player.Edit("A", 1, 390);
        game.Player.Edit("A", 2, 0);
        var sent = WaitOutTheChange(game);
        game.Answer(game.Serve(new[] { sent[5] }));
        game.Settle("A");
        Assert.Equal(new[] { 390, 0 }, game.Host.Row("A").Take(2));
        Assert.Equal(new[] { 390, 0 }, game.Player.Row("A").Take(2));
    }

    [Fact]
    public void No_answer_and_then_a_clanmates_value_drops_the_edit()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Tick();
        var sent = WaitOutTheChange(game);
        game.Mate("A", 1, 400);
        game.Answer(game.Serve(new[] { sent[5] }));
        Assert.Equal(400, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(400, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void Taking_back_a_drag_while_waiting_for_the_host_sends_no_second_change()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Serve(game.Tick());
        game.Player.Edit("A", 1, 390);
        var sent = WaitOutTheChange(game);
        game.Player.Edit("A", 1, 371);
        game.Answer(game.Serve(new[] { sent[5] }));
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void A_host_without_the_pack_is_asked_less_and_less_often()
    {
        var game = new RecruitmentGame();
        game.Player.Edit("A", 1, 371);
        var times = new List<int>();
        for (int second = 1; second <= 110; second++)
            if (game.Tick(1f).Count > 0) times.Add(second);
        // 3, 6, 12, 24 and then 30 seconds apart.
        Assert.Equal(new[] { 1, 4, 10, 22, 46, 76, 106 }, times);
        Assert.Empty(game.Player.Changes());
    }

    [Fact]
    public void A_host_without_the_pack_is_left_alone_once_the_player_looks_away_with_nothing_to_save()
    {
        var game = new RecruitmentGame();
        game.Tick(1f);
        game.Player.Active = null;
        int before = game.Player.Sent.Count;
        for (int second = 0; second < 120; second++) game.Tick(1f);
        Assert.Equal(before, game.Player.Sent.Count);
    }

    [Fact]
    public void An_edit_keeps_asking_a_silent_host_after_the_player_looks_away()
    {
        var game = new RecruitmentGame();
        game.Player.Edit("A", 1, 371);
        game.Tick(1f);
        game.Player.Active = null;
        var times = new List<int>();
        for (int second = 2; second <= 110; second++)
            if (game.Tick(1f).Count > 0) times.Add(second);
        // The same backoff as on screen, and never a change before the host has answered.
        Assert.Equal(new[] { 4, 10, 22, 46, 76, 106 }, times);
        Assert.Empty(game.Player.Changes());
    }

    [Fact]
    public void An_edit_made_with_nothing_on_screen_reaches_a_host_that_has_not_answered_yet()
    {
        // The panel was open on the map for less than a tick: the edit is the only thing that
        // says fief A was touched, and the host has not answered anything so far.
        var game = new RecruitmentGame();
        game.Player.Active = null;
        game.Player.Edit("A", 1, 371);
        var asked = Assert.Single(game.Tick());
        Assert.Equal(("A", 0), (asked.TownId, asked.Field));
        game.Answer(game.Serve(new[] { asked }));
        for (int second = 0; second < 5; second++) game.Round(1f);
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    // ---- Several fiefs ----

    [Fact]
    public void Leaving_a_fief_does_not_stop_its_change()
    {
        foreach (var next in new[] { null, "B" })
        {
            var game = Opened();
            game.Player.Edit("A", 1, 371);
            game.Player.Active = next;
            for (int second = 0; second < 5; second++) game.Round(1f);
            Assert.Equal(371, game.Host.Row("A")[0]);
            Assert.Equal(371, game.Player.Row("A")[0]);
            Assert.Equal(new[] { (336, 371) }, Limits(game));
            if (next != null) continue;
            int before = game.Player.Sent.Count;
            for (int second = 0; second < 30; second++) game.Round(1f);
            Assert.Equal(before, game.Player.Sent.Count);
        }
    }

    [Fact]
    public void A_change_on_the_wire_survives_a_visit_to_another_fief()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Player.Active = "B";
        game.Round();
        Assert.Equal(270, game.Player.Row("B")[0]);
        game.Answer(game.Serve(change));
        game.Player.Active = "A";
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(new[] { (336, 371) }, Limits(game));
    }

    [Fact]
    public void A_fief_picked_in_the_selector_is_saved_without_visiting_it()
    {
        var game = Opened();
        // The panel moved to B and back between two ticks. Only the edit says B was touched.
        game.Player.Edit("B", 1, 310);
        for (int second = 0; second < 5; second++) game.Round(1f);
        Assert.Equal(310, game.Host.Row("B")[0]);
        Assert.Equal(new[] { 310, 0, 1, 1, 0, 0, 0, 1 }, game.Player.Row("B"));
        Assert.Equal(new[] { (270, 310) }, Limits(game, "B"));
        Assert.Equal(HostA, game.Host.Row("A"));
    }

    [Fact]
    public void An_edit_in_one_fief_is_never_sent_as_another_fiefs_value()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Serve(game.Tick());
        game.Player.Active = "B";
        game.Player.Edit("B", 1, 390);
        game.Settle("B", "A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(390, game.Host.Row("B")[0]);
        Assert.DoesNotContain(game.Player.Changes(), o => o.TownId == "A" && o.Value == 390);
    }

    [Fact]
    public void Edits_in_nine_fiefs_all_land()
    {
        var game = new RecruitmentGame();
        var towns = Enumerable.Range(1, 9).Select(i => "T" + i).ToArray();
        foreach (var town in towns) game.Host.Set(town, 100, 0, 1, 1, 0, 0, 0, 1);
        for (int i = 0; i < towns.Length; i++)
        {
            game.Player.Active = towns[i];
            game.Round();
            game.Player.Edit(towns[i], 1, 350 + i);
        }
        game.Player.Active = null;
        for (int second = 0; second < 10; second++) game.Round(1f);
        for (int i = 0; i < towns.Length; i++)
        {
            Assert.Equal(350 + i, game.Host.Row(towns[i])[0]);
            Assert.Equal(350 + i, game.Player.Row(towns[i])[0]);
        }
        Assert.Equal(9, game.Player.Changes().Length);
    }

    // ---- Losing a fief ----

    [Fact]
    public void A_lost_fief_forgets_its_edit_even_when_it_comes_back()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Player.Ledger.Forget("A");
        int before = game.Player.Sent.Count;
        // Nothing tracks the fief now, so a late answer changes nothing on this PC.
        game.Player.Leftover("A", 1, 371);
        game.Answer(new[] { new RecruitmentAnswer("A", change[0].Sequence, HostA, new int[8]) });
        Assert.Equal(371, game.Player.Row("A")[0]);
        game.Settle("A");
        Assert.Equal(HostA, game.Player.Row("A"));
        Assert.DoesNotContain(game.Player.Sent.Skip(before), o => o.Field > 0);
    }

    [Fact]
    public void An_edit_the_host_never_heard_about_is_forgotten_with_the_fief()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        game.Player.Ledger.Forget("A");
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
        Assert.Equal(HostA, game.Host.Row("A"));
    }

    // ---- Input checks ----

    [Fact]
    public void Values_outside_a_settings_range_are_not_edits()
    {
        var game = Opened();
        game.Player.Ledger.NoteEdit("A", 1, 336, -1);
        game.Player.Ledger.NoteSet("A", 1, -1);
        game.Player.Ledger.NoteSet("A", 2, 2);
        game.Player.Ledger.NoteEdit("A", 2, 1, 2);
        game.Player.Ledger.NoteEdit("A", 9, 0, 1);
        game.Player.Ledger.NoteEdit("A", 0, 0, 1);
        game.Player.Ledger.NoteEdit("", 1, 336, 371);
        game.Settle("A");
        Assert.Empty(game.Player.Changes());
    }

    [Fact]
    public void A_limit_above_a_thousand_is_sent_like_any_other()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 900);
        game.Player.Edit("A", 1, 1200);
        game.Settle("A");
        Assert.Equal(1200, game.Host.Row("A")[0]);
        Assert.Equal(1200, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (336, 1200) }, Limits(game));
    }

    [Fact]
    public void A_whole_row_swapped_in_sends_only_what_differs_from_the_host()
    {
        // What a copy button does to a fief this PC never opened: all eight settings arrive at
        // once.
        var game = Opened();
        var copied = new[] { 371, 1, 1, 1, 0, 0, 0, 1 };
        game.Player.Swap("B", copied);
        for (int second = 0; second < 10; second++) game.Round(1f);
        Assert.Equal(copied, game.Host.Row("B"));
        Assert.Equal(copied, game.Player.Row("B"));
        // B had 270 with regional recruitment off. The other six settings already matched.
        Assert.Equal(new[] { (1, 270, 371), (2, 0, 1) },
            game.Player.Changes().Select(o => (o.Field, o.Expected, o.Value)).ToArray());
    }

    [Fact]
    public void A_copy_that_equals_what_this_PC_showed_still_replaces_what_the_host_has()
    {
        // IG makes a row with its defaults for every owned fief. B was never opened here, so
        // this PC shows those defaults while the host has B's saved 270.
        var game = Opened();
        var local = (int[])game.Player.Row("B").Clone();
        Assert.NotEqual(local, game.Host.Row("B"));
        game.Player.Swap("B", local);
        for (int second = 0; second < 10; second++) game.Round(1f);
        Assert.Equal(local, game.Host.Row("B"));
        Assert.Equal(local, game.Player.Row("B"));
    }

    [Fact]
    public void A_reset_before_the_host_first_answers_still_reaches_the_host()
    {
        var game = new RecruitmentGame();
        var fresh = (int[])game.Player.Row("A").Clone();
        game.Player.Swap("A", fresh);
        game.Settle("A");
        Assert.Equal(fresh, game.Host.Row("A"));
        Assert.Equal(fresh, game.Player.Row("A"));
    }

    [Fact]
    public void A_reset_of_the_fief_on_screen_asks_the_host_at_once()
    {
        var game = Opened();
        game.Player.Swap("A", 100, 0, 1, 1, 0, 0, 0, 0);
        // No five second wait: the very next tick asks what the host has.
        var asked = Assert.Single(game.Tick());
        Assert.Equal(("A", 0), (asked.TownId, asked.Field));
        game.Answer(game.Serve(new[] { asked }));
        game.Settle("A");
        Assert.Equal(new[] { 100, 0, 1, 1, 0, 0, 0, 0 }, game.Host.Row("A"));
    }

    [Fact]
    public void A_copy_is_not_undone_by_a_clanmates_change_made_before_it()
    {
        // The random test found this order: a question is answered, then a clanmate changes
        // the limit, then the player copies 371 onto the fief, and only then the old answer
        // arrives. That answer is older than the copy and must not be where the copy starts.
        var game = Opened();
        var asked = game.Tick(5.1f);
        var old = game.Serve(asked);
        game.Mate("A", 1, 410);
        game.Player.Swap("A", 371, 1, 1, 1, 0, 0, 0, 1);
        game.Answer(old);
        // Nothing is sent from the old answer. The host is asked again at once instead.
        var again = Assert.Single(game.Tick());
        Assert.Equal(("A", 0), (again.TownId, again.Field));
        game.Answer(game.Serve(new[] { again }));
        game.Settle("A");
        Assert.Equal(371, game.Host.Row("A")[0]);
        Assert.Equal(371, game.Player.Row("A")[0]);
        Assert.Equal(new[] { (410, 371) }, Limits(game));
    }

    [Fact]
    public void A_reset_survives_an_earlier_change_of_the_same_setting_being_refused()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Mate("A", 1, 400);
        game.Player.Swap("A", 100, 0, 1, 1, 0, 0, 0, 0);
        game.Answer(game.Serve(change));
        game.Settle("A");
        Assert.Equal(new[] { 100, 0, 1, 1, 0, 0, 0, 0 }, game.Host.Row("A"));
        Assert.Equal(new[] { 100, 0, 1, 1, 0, 0, 0, 0 }, game.Player.Row("A"));
        Assert.Equal(new[] { (336, 371), (400, 100) }, Limits(game));
    }

    [Fact]
    public void A_reset_survives_an_earlier_change_of_the_same_setting_landing()
    {
        var game = Opened();
        game.Player.Edit("A", 1, 371);
        var change = game.Tick();
        game.Player.Swap("A", 100, 0, 1, 1, 0, 0, 0, 0);
        game.Answer(game.Serve(change));
        game.Settle("A");
        Assert.Equal(new[] { 100, 0, 1, 1, 0, 0, 0, 0 }, game.Host.Row("A"));
        Assert.Equal(new[] { (336, 371), (371, 100) }, Limits(game));
    }

    [Fact]
    public void An_answer_for_a_fief_nobody_opened_is_ignored()
    {
        var game = new RecruitmentGame();
        Assert.Null(game.Player.Ledger.Receive("B", 1, new[] { 270, 0, 1, 1, 0, 0, 0, 1 }, out _));
        Assert.Null(game.Player.Ledger.Wants("B"));
        Assert.False(game.Player.Ledger.HostAnswered);
    }

    [Theory]
    [InlineData(0, 3f)]
    [InlineData(1, 6f)]
    [InlineData(2, 12f)]
    [InlineData(3, 24f)]
    [InlineData(4, 30f)]
    [InlineData(9, 30f)]
    public void Questions_back_off_and_changes_keep_a_fixed_delay(int retries, float seconds)
    {
        Assert.Equal(seconds, GarrisonRecruitmentLedger.RetryDelay(field: 0, retries));
        Assert.Equal(3f, GarrisonRecruitmentLedger.RetryDelay(field: 1, retries));
    }
}
