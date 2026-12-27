extern alias IgHarness;

using IgHarness::CoodszCoopCompat.Harness;

namespace ImprovedGarrisons.CoopCompat.Tests;

// The real recruitment client and server end to end, with the real campaign record behind the
// host, over stand ins for the game (tests/harness). The cases share
// statics, so they all live in this one class and never run at the same time.
public sealed class GarrisonRecruitmentHarnessTests
{
    private const int Runs = 300;

    [Fact]
    public void Alone_every_last_edit_reaches_the_host_and_the_save() => RunAll(0);

    [Fact]
    public void With_a_clanmate_on_other_settings_both_players_keep_their_values() => RunAll(1);

    [Fact]
    public void With_a_clanmate_on_the_same_settings_client_host_and_save_agree() => RunAll(2);

    [Fact]
    public void A_late_copy_after_a_clanmate_set_the_value_back_is_ignored() =>
        Pass(GarrisonHarness.LateCopyAfterClanmateResetIsIgnored());

    [Fact]
    public void A_change_from_a_stale_value_is_refused_and_the_host_row_comes_back() =>
        Pass(GarrisonHarness.StaleChangeIsRefusedWithTheHostRow());

    [Fact]
    public void After_a_clan_transfer_the_new_owner_starts_fresh() =>
        Pass(GarrisonHarness.ClanTransferStartsTheNewOwnerFresh());

    [Fact]
    public void A_fief_lost_and_won_back_between_ticks_while_looking_elsewhere_forgets_the_edit() =>
        Pass(GarrisonHarness.HeldFiefLostAndRegainedBetweenTicksForgetsTheEdit());

    [Fact]
    public void A_fief_lost_and_won_back_between_ticks_while_on_screen_forgets_the_edit() =>
        Pass(GarrisonHarness.ActiveFiefLostAndRegainedBetweenTicksForgetsTheEdit());

    [Fact]
    public void A_fief_lost_with_no_event_forgets_the_edit_at_the_next_tick() =>
        Pass(GarrisonHarness.FiefLostWithNoEventForgetsTheEditAtTheNextTick());

    [Fact]
    public void An_edit_made_before_the_handler_exists_is_kept() =>
        Pass(GarrisonHarness.EditBeforeTheHandlerExistsIsKept());

    [Fact]
    public void An_edit_made_after_the_first_attach_window_is_dropped() =>
        Pass(GarrisonHarness.EditAfterTheFirstAttachWindowIsDropped());

    [Fact]
    public void Editing_another_fief_from_the_selector_is_saved_on_the_host() =>
        Pass(GarrisonHarness.SelectorEditOfAnotherFiefIsSaved());

    [Fact]
    public void A_retracted_panel_on_the_map_with_nothing_waiting_sends_nothing() =>
        Pass(GarrisonHarness.RetractedPanelOnTheMapSendsNothing());

    [Fact]
    public void Reset_Settings_in_the_panel_reaches_the_host() =>
        Pass(GarrisonHarness.ResetSettingsReachesTheHost());

    [Fact]
    public void Settings_copied_to_another_fief_reach_the_host_for_that_fief() =>
        Pass(GarrisonHarness.CopiedSettingsReachTheHostForTheOtherFief());

    [Fact]
    public void A_question_stores_nothing_and_the_first_change_starts_from_what_the_fief_used() =>
        Pass(GarrisonHarness.AQuestionStoresNothingAndTheFirstChangeStartsFromWhatTheFiefUsed());

    [Fact]
    public void A_high_unset_limit_is_shown_as_it_is_and_kept_when_another_setting_changes() =>
        Pass(GarrisonHarness.AHighUnsetLimitIsShownAsItIsAndKeptWhenAnotherSettingChanges());

    [Fact]
    public void An_edit_then_a_reset_before_the_handler_exists_still_resets_the_host() =>
        Pass(GarrisonHarness.AnEditThenAResetBeforeTheHandlerExistsStillResetsTheHost());

    [Fact]
    public void A_new_limit_IGs_panel_could_not_set_is_refused() =>
        Pass(GarrisonHarness.ANewLimitIGsPanelCouldNotSetIsRefused());

    [Fact]
    public void A_copy_of_a_high_limit_the_host_showed_is_taken() =>
        Pass(GarrisonHarness.ACopyOfAHighLimitTheHostShowedIsTaken());

    [Fact]
    public void The_highest_number_there_is_is_never_taken_as_a_new_limit() =>
        Pass(GarrisonHarness.TheHighestNumberThereIsIsNeverTakenAsANewLimit());

    [Fact]
    public void A_negative_unset_limit_reads_as_zero() =>
        Pass(GarrisonHarness.ANegativeUnsetLimitReadsAsZero());

    [Fact]
    public void A_fief_IG_says_nothing_about_is_answered_without_storing_a_row() =>
        Pass(GarrisonHarness.AFiefIgSaysNothingAboutIsAnsweredWithoutStoringARow());

    [Fact]
    public void A_copy_that_equals_this_PCs_row_still_replaces_the_hosts_values() =>
        Pass(GarrisonHarness.ACopyThatEqualsThisPcsRowStillReplacesTheHostsValues());

    [Fact]
    public void A_reset_before_the_handler_exists_reaches_the_host() =>
        Pass(GarrisonHarness.AResetBeforeTheHandlerExistsReachesTheHost());

    [Fact]
    public void A_reset_before_the_first_answer_still_reaches_the_host() =>
        Pass(GarrisonHarness.AResetBeforeTheFirstAnswerStillReachesTheHost());

    [Fact]
    public void The_panel_is_redrawn_only_when_an_answer_changed_the_row() =>
        Pass(GarrisonHarness.ThePanelIsRedrawnOnlyWhenTheRowChanged());

    [Fact]
    public void Closing_the_handler_removes_its_owner_listener() =>
        Pass(GarrisonHarness.ClosingTheHandlerRemovesItsOwnerListener());

    private static void RunAll(int play)
    {
        for (int seed = 1; seed <= Runs; seed++)
            Pass(GarrisonHarness.RandomPlay(seed, play));
    }

    private static void Pass(string? problem) => Assert.True(problem == null, problem);
}
