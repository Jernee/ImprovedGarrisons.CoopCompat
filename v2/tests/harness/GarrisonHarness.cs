using System;
using System.IO;
using System.Linq;
using ImprovedGarrisons.ImprovedGarrisonsUI;
using ImprovedGarrisons.SaveSystem.SaveData.DataTypes;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;

namespace CoodszCoopCompat.Harness
{
    // The real Improved Garrisons recruitment client and server, played end to end in one
    // process. Every method returns null when the case passes, or what went wrong with a trace.
    // The cases share statics, so run them one at a time.
    public static class GarrisonHarness
    {
        // play 0: the player alone. 1: a clanmate edits other settings. 2: both edit the same ones.
        public static string? RandomPlay(int seed, int play) =>
            Run(log => RandomSession.Run(seed, play, log), "seed " + seed + ", play " + play);

        // A late copy of the player's change arrives after a clanmate set the value back. The
        // server already handled that sequence, so the clanmate's value stays and is saved.
        public static string? LateCopyAfterClanmateResetIsIgnored() => Run(log =>
        {
            using var world = new World(attach: false);
            var start = (int[])World.StartA.Clone();
            start[1] = 0;
            world.SetHostRow(world.A, start);
            var mate = world.Clanmate("clanmate");
            world.SendOrder(world.Peer, world.A, 2, 2, 0, 1);
            Check(world.HostRow(world.A)![1] == 1, "the player's change did not land: " + World.Show(world.HostRow(world.A)));
            world.SendOrder(mate, world.A, 4, 2, 1, 0);
            Check(world.HostRow(world.A)![1] == 0, "the clanmate's change did not land: " + World.Show(world.HostRow(world.A)));
            var answer = world.SendOrder(world.Peer, world.A, 2, 2, 0, 1);
            Check(world.HostRow(world.A)![1] == 0, "the late copy turned regional recruitment back on: " + World.Show(world.HostRow(world.A)));
            Check(answer != null && answer.Values[1] == 0, "the late copy's answer was not the host row: " + World.Show(answer?.Values));
            CheckSaved(world, world.A);
            return null;
        });

        // The player changes the limit from 336 while a clanmate already moved it to 400. The
        // server refuses the change, answers with 400, and the client shows 400.
        public static string? StaleChangeIsRefusedWithTheHostRow() => Run(log =>
        {
            using var world = Opened();
            world.Edit(world.A, 1, 371);
            world.ClientTick(0.25f);
            var change = world.ClientLink.Unsent.LastOrDefault();
            Check(change != null && change.Field == 1 && change.Expected == 336 && change.Value == 371,
                "the client did not send 336->371: " + (change == null ? "nothing" : World.Show(change)));
            var mate = world.Clanmate("clanmate");
            world.SendOrder(mate, world.A, 1, 1, 336, 400);
            Check(world.HostRow(world.A)![0] == 400, "the clanmate's 400 did not land");

            world.DeliverAll();
            var answer = world.HostTick().FirstOrDefault(a => a.Peer == world.Peer && a.State.Sequence == change!.Sequence).State;
            Check(answer != null, "the server did not answer the stale change");
            Check(world.HostRow(world.A)![0] == 400, "the server applied the stale change: " + World.Show(world.HostRow(world.A)));
            Check(answer!.Values.SequenceEqual(world.HostRow(world.A)!), "the answer " + World.Show(answer.Values) +
                " is not the host row " + World.Show(world.HostRow(world.A)));
            world.Answer(answer);
            world.ClientTick(0.25f);
            Check(world.ClientRow(world.A)[0] == 400, "the client shows " + world.ClientRow(world.A)[0] + " instead of 400");

            int mark = world.ClientLink.Sent.Count;
            world.Exchange(15, 1f);
            Check(!world.ClientLink.Sent.Skip(mark).Any(o => o.Field == 1 && o.Value == 371),
                "the client sent 371 again after the host refused it");
            CheckSame(world, world.A);
            Check(world.HostRow(world.A)![0] == 400, "the host ended on " + world.HostRow(world.A)![0]);
            CheckSaved(world, world.A);
            return null;
        });

        // A fief changes clan. The new owner's question gets what the fief uses with no row,
        // never the old owner's values, and stores nothing. The old campaign record is gone, and
        // the new owner's first change makes a row that survives the cleanup. Run with and
        // without IG's own owner hook deleting the host's row first.
        public static string? ClanTransferStartsTheNewOwnerFresh() => Run(log =>
        {
            foreach (bool igDropsRow in new[] { true, false })
            {
                string variant = igDropsRow ? " (IG dropped the row)" : " (IG kept the row)";
                using var world = Opened();
                world.Edit(world.A, 1, 371);
                world.Exchange(4, 0.25f);
                Check(world.HostRow(world.A)![0] == 371, "the 371 did not land" + variant);
                Check(world.Saved(world.A)?[0] == 371, "the 371 was not saved" + variant);

                if (igDropsRow)
                    world.DropHostRow(world.A);
                var next = new Clan("next");
                world.ChangeOwner(world.A, next);
                var newOwner = world.Clanmate("new owner", next);
                var answer = world.SendOrder(newOwner, world.A, 1, 0, 0, 0);
                Check(answer != null, "the new owner got no answer" + variant);
                Check(answer!.Values.SequenceEqual(World.Unset), "the new owner got " + World.Show(answer.Values) +
                    " instead of " + World.Show(World.Unset) + variant);
                Check(world.SavedRecord(world.A) == null, "the old record is still saved: " + world.SavedRecord(world.A) + variant);
                Check(!GarrisonRecruitment.RecordWasCleared("A"), "the recorded fief marker is still set" + variant);
                Check(world.HostSettings(world.A, false) == null, "a question stored a row for the new owner" + variant);

                world.SendOrder(newOwner, world.A, 2, 1, World.Unset[0], 120);
                var again = world.SendOrder(newOwner, world.A, 3, 0, 0, 0);
                Check(again != null && again.Values[0] == 120, "the new owner's 120 did not stay: " + World.Show(again?.Values) + variant);
                Check(world.HostSettings(world.A, false) != null, "the cleanup deleted the new owner's row" + variant);
                Check(world.SavedRecord(world.A)?.StartsWith("next|120,") == true, "the new owner's row was saved as " +
                    (world.SavedRecord(world.A) ?? "nothing") + variant);
            }
            return null;
        });

        // The player has a change on the wire for A, looks at B, and A is lost and won back
        // before the next tick. The client forgets the change and does not send it again.
        public static string? HeldFiefLostAndRegainedBetweenTicksForgetsTheEdit() => Run(log =>
        {
            using var world = Opened();
            SendChange(world);
            world.Stand(world.B);
            world.Panel(world.B, UiState.Expanded);
            world.ClientTick(0.25f);
            world.ChangeOwner(world.A, new Clan("lost"));
            world.ChangeOwner(world.A, world.Clan);
            CheckForgotten(world);
            return null;
        });

        // Same with A still on screen.
        public static string? ActiveFiefLostAndRegainedBetweenTicksForgetsTheEdit() => Run(log =>
        {
            using var world = Opened();
            SendChange(world);
            world.ChangeOwner(world.A, new Clan("lost"));
            world.ChangeOwner(world.A, world.Clan);
            CheckForgotten(world);
            return null;
        });

        // The owner clan changes with no event. The next tick sees A is not the player's and
        // forgets it, so winning it back later does not bring the change back.
        public static string? FiefLostWithNoEventForgetsTheEditAtTheNextTick() => Run(log =>
        {
            using var world = Opened();
            SendChange(world);
            world.Stand(world.B);
            world.Panel(world.B, UiState.Expanded);
            world.ClientTick(0.25f);
            world.A.Settlement.OwnerClan = new Clan("lost");
            world.ClientTick(0.25f);
            world.A.Settlement.OwnerClan = world.Clan;
            CheckForgotten(world);
            return null;
        });

        // An edit made after IG is set up and before the connection's handler exists is kept
        // and reaches the host once the handler is built.
        public static string? EditBeforeTheHandlerExistsIsKept() => Run(log =>
        {
            using var world = new World(attach: false, staging: true);
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            Check(world.Edit(world.A, 1, 310), "the edit was not noted");
            world.Attach();
            GarrisonRecruitmentClient.EndStagingWindow();
            world.Exchange(10, 1f);
            Check(world.ClientLink.Sent.Any(o => o.Field == 1 && o.Expected == 336 && o.Value == 310),
                "the client never sent 336->310: " + string.Join(" | ", world.ClientLink.Sent.Select(World.Show)));
            CheckSame(world, world.A);
            Check(world.HostRow(world.A)![0] == 310, "the host ended on " + world.HostRow(world.A)![0]);
            CheckSaved(world, world.A);
            return null;
        });

        // Outside that first window (a later reconnect) such an edit is dropped and the host
        // values stand.
        public static string? EditAfterTheFirstAttachWindowIsDropped() => Run(log =>
        {
            using var world = new World(attach: false, staging: false);
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            world.Edit(world.A, 1, 310);
            world.Attach();
            world.Exchange(10, 1f);
            Check(!world.ClientLink.Sent.Any(o => o.Field > 0),
                "the client sent a change: " + string.Join(" | ", world.ClientLink.Sent.Select(World.Show)));
            CheckSame(world, world.A);
            Check(world.HostRow(world.A)![0] == 336, "the host ended on " + world.HostRow(world.A)![0]);
            Check(world.SavedRecord(world.A) == null, "a record was saved: " + world.SavedRecord(world.A));
            return null;
        });

        // The hero stands in A and the panel's selector shows B. An edit of B is saved on the
        // host. The same works from the map with the hero in no fief.
        public static string? SelectorEditOfAnotherFiefIsSaved() => Run(log =>
        {
            using var world = Opened();
            world.Panel(world.B, UiState.Expanded);
            Check(world.Edit(world.B, 1, 310), "the edit of B was not noted");
            world.Exchange(10, 1f);
            Check(world.ClientLink.Sent.Any(o => o.TownId == "B" && o.Field == 1 && o.Value == 310), "no change for B was sent");
            CheckSame(world, world.B);
            Check(world.HostRow(world.B)![0] == 310, "the host has B at " + world.HostRow(world.B)![0]);
            CheckSaved(world, world.B);

            world.Stand(null);
            world.Panel(world.C, UiState.Expanded);
            Check(world.Edit(world.C, 1, 320), "the edit of C from the map was not noted");
            world.Exchange(10, 1f);
            CheckSame(world, world.C);
            Check(world.HostRow(world.C)![0] == 320, "the host has C at " + world.HostRow(world.C)![0]);
            CheckSaved(world, world.C);
            return null;
        });

        // With the panel retracted on the map and nothing waiting, the client sends nothing.
        public static string? RetractedPanelOnTheMapSendsNothing() => Run(log =>
        {
            using var world = Opened();
            world.Edit(world.A, 1, 371);
            world.Exchange(10, 1f);
            Check(world.HostRow(world.A)![0] == 371, "the 371 did not land");
            world.Stand(null);
            world.Panel(world.B, UiState.Retracted);
            int mark = world.ClientLink.Sent.Count;
            for (int i = 0; i < 12; i++)
                world.ClientTick(5.1f);
            Check(world.ClientLink.Sent.Count == mark,
                "the client sent " + string.Join(" | ", world.ClientLink.Sent.Skip(mark).Select(World.Show)));
            return null;
        });

        // ---- Helpers ----

        // Hero and panel on A, and the client has the host's values for it.
        // "Reset Settings" swaps in a fresh row without calling a setter. Every setting that
        // changed goes to the host.
        public static string? ResetSettingsReachesTheHost() => Run(log =>
        {
            using var world = Opened();
            world.Reset(world.A);
            var fresh = GarrisonRecruitment.Read(new GarrisonSettings());
            Check(world.ClientRow(world.A).SequenceEqual(fresh), "the reset row is " + World.Show(world.ClientRow(world.A)));
            world.Exchange(12, 1f);
            Check(world.HostRow(world.A)!.SequenceEqual(fresh), "the host has " + World.Show(world.HostRow(world.A)) +
                " after the reset, not " + World.Show(fresh));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // A copy button gives another fief a copy of this fief's row. The other fief was never
        // opened on this PC, so nothing is known about its old values, and it is not on screen.
        public static string? CopiedSettingsReachTheHostForTheOtherFief() => Run(log =>
        {
            using var world = Opened();
            world.Edit(world.A, 1, 371);
            world.Exchange(4, 0.25f);
            Check(world.HostRow(world.A)![0] == 371, "the 371 did not land in A");
            world.CopyRow(world.A, world.B);
            var copied = world.ClientRow(world.A);
            world.Exchange(20, 1f);
            Check(world.HostRow(world.B)!.SequenceEqual(copied), "the host has " + World.Show(world.HostRow(world.B)) +
                " for B, not the copied " + World.Show(copied));
            CheckSame(world, world.B);
            CheckSaved(world, world.B);
            CheckSame(world, world.A);
            return null;
        });

        // Looking at a fief nobody set up stores nothing on the host and shows what the fief
        // really uses. The first change makes the row from those values plus the change.
        public static string? AQuestionStoresNothingAndTheFirstChangeStartsFromWhatTheFiefUsed() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            Check(world.HostSettings(world.C, false) == null, "a question stored a row on the host");
            Check(world.SavedRecord(world.C) == null, "a question saved a record: " + world.SavedRecord(world.C));
            Check(world.ClientRow(world.C).SequenceEqual(World.Unset), "the panel shows " + World.Show(world.ClientRow(world.C)) +
                " instead of what the fief uses, " + World.Show(World.Unset));

            world.Edit(world.C, 2, 0);
            world.Exchange(4, 0.25f);
            var expected = (int[])World.Unset.Clone();
            expected[1] = 0;
            Check(world.HostRow(world.C) != null && world.HostRow(world.C)!.SequenceEqual(expected), "the host row is " +
                World.Show(world.HostRow(world.C)) + " instead of " + World.Show(expected));
            CheckSame(world, world.C);
            CheckSaved(world, world.C);
            return null;
        });

        // The host's config gives a fief nobody set up a high limit. The player sees that
        // limit, the question stores nothing, and changing another setting keeps the limit.
        public static string? AHighUnsetLimitIsShownAsItIsAndKeptWhenAnotherSettingChanges() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.HostIg.UnsetLimit = 5000;
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            var shown = (int[])World.Unset.Clone();
            shown[0] = 5000;
            Check(world.HostSettings(world.C, false) == null, "a question stored a row on the host");
            Check(world.ClientRow(world.C).SequenceEqual(shown), "the panel shows " + World.Show(world.ClientRow(world.C)) +
                " instead of " + World.Show(shown));

            world.Edit(world.C, 2, 0);
            world.Exchange(4, 0.25f);
            shown[1] = 0;
            Check(world.HostRow(world.C) != null && world.HostRow(world.C)!.SequenceEqual(shown), "the host row is " +
                World.Show(world.HostRow(world.C)) + " instead of " + World.Show(shown));
            CheckSame(world, world.C);
            CheckSaved(world, world.C);
            return null;
        });

        // The server only takes a new limit IG's own panel could have put on the fief: up to
        // 2500, or up to the garrison's size where that is higher. The panel goes back to the
        // host's value, and a limit inside the range still works after.
        public static string? ANewLimitIGsPanelCouldNotSetIsRefused() => Run(log =>
        {
            using var world = Opened();
            // With no garrison party IG's slider stops at 350, whatever a party could hold.
            ImprovedGarrisons.Main.PartyManagement.Capacity = 3000;
            world.A.GarrisonParty = null;
            world.Edit(world.A, 1, 2501);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 336, "a fief with no garrison took 2501: " + World.Show(world.HostRow(world.A)));
            CheckSame(world, world.A);

            world.A.GarrisonParty = new();
            ImprovedGarrisons.Main.PartyManagement.Capacity = 1000;
            world.Edit(world.A, 1, 2501);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 336, "the host took 2501 with a garrison size of 1000: " +
                World.Show(world.HostRow(world.A)));
            CheckSame(world, world.A);
            world.Edit(world.A, 1, 2500);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 2500, "the host refused 2500: " + World.Show(world.HostRow(world.A)));
            CheckSame(world, world.A);

            ImprovedGarrisons.Main.PartyManagement.Capacity = 3000;
            world.Edit(world.A, 1, 2800);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 2800, "the host refused 2800 with a garrison size of 3000: " +
                World.Show(world.HostRow(world.A)));
            world.Edit(world.A, 1, int.MaxValue);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 2800, "the host took the highest number there is: " +
                World.Show(world.HostRow(world.A)));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // A copy button writes another fief's limit. A limit the host showed this player is
        // taken for the clan's other fiefs too, also when no slider or reset could set it. One
        // above it is still refused.
        public static string? ACopyOfAHighLimitTheHostShowedIsTaken() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.HostIg.UnsetLimit = 5000;
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            var copied = world.ClientRow(world.C);
            Check(copied[0] == 5000, "the panel shows " + World.Show(copied) + " for the fief nobody set up");
            world.CopyRow(world.C, world.A);
            world.Exchange(20, 1f);
            Check(world.HostRow(world.A)!.SequenceEqual(copied), "the host has " + World.Show(world.HostRow(world.A)) +
                " for A, not the copied " + World.Show(copied));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);

            world.Edit(world.A, 1, 5001);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 5000, "the host took 5001: " + World.Show(world.HostRow(world.A)));
            CheckSame(world, world.A);
            return null;
        });

        // A host config that holds the highest number there is. The fief nobody set up shows
        // it, and a copy of that fief brings the other settings over but not that limit.
        public static string? TheHighestNumberThereIsIsNeverTakenAsANewLimit() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.HostIg.UnsetLimit = int.MaxValue;
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            var shown = world.ClientRow(world.C);
            Check(shown[0] == int.MaxValue, "the panel shows " + World.Show(shown) + " for the fief nobody set up");
            world.CopyRow(world.C, world.A);
            world.Exchange(20, 1f);
            var expected = (int[])shown.Clone();
            expected[0] = World.StartA[0];
            Check(world.HostRow(world.A)!.SequenceEqual(expected), "the host has " + World.Show(world.HostRow(world.A)) +
                " for A, not " + World.Show(expected));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // IG's config file holds a negative limit for fiefs nobody set up. The answer shows
        // zero, so the player's panel takes it and the fief's other settings still sync.
        public static string? ANegativeUnsetLimitReadsAsZero() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.HostIg.UnsetLimit = -5;
            world.SetClientRow(world.C, World.StartA);
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            var shown = (int[])World.Unset.Clone();
            shown[0] = 0;
            Check(world.ClientRow(world.C).SequenceEqual(shown), "the panel shows " + World.Show(world.ClientRow(world.C)) +
                " instead of " + World.Show(shown));
            world.Edit(world.C, 2, 0);
            world.Exchange(4, 0.25f);
            shown[1] = 0;
            Check(world.HostRow(world.C) != null && world.HostRow(world.C)!.SequenceEqual(shown), "the host row is " +
                World.Show(world.HostRow(world.C)) + " instead of " + World.Show(shown));
            CheckSame(world, world.C);
            return null;
        });

        // IG gives no settings for the fief. The question is answered with what a new row would
        // hold, and still stores nothing.
        public static string? AFiefIgSaysNothingAboutIsAnsweredWithoutStoringARow() => Run(log =>
        {
            using var world = new World();
            world.DropHostRow(world.C);
            world.HostIg.Silent = true;
            // Something else on this PC's row, so the host's answer is what makes it fresh.
            world.SetClientRow(world.C, World.StartA);
            world.Stand(world.C);
            world.Panel(world.C, UiState.Expanded);
            world.Exchange(3, 0.25f);
            var fresh = GarrisonRecruitment.Read(new GarrisonSettings());
            Check(world.HostSettings(world.C, false) == null, "a question stored a row on the host");
            Check(world.ClientRow(world.C).SequenceEqual(fresh), "the panel shows " + World.Show(world.ClientRow(world.C)) +
                " instead of " + World.Show(fresh));
            return null;
        });

        // "Reset Settings" before the handler exists, in the window where early input is kept.
        public static string? AResetBeforeTheHandlerExistsReachesTheHost() => Run(log =>
        {
            using var world = new World(attach: false, staging: true);
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            world.Reset(world.A);
            var fresh = GarrisonRecruitment.Read(new GarrisonSettings());
            world.Attach();
            world.Exchange(20, 1f);
            Check(world.HostRow(world.A)!.SequenceEqual(fresh), "the host has " + World.Show(world.HostRow(world.A)) +
                " after the staged reset, not " + World.Show(fresh));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // An edit and then "Reset Settings", both before the handler exists. The reset puts the
        // limit back where this PC's row started, which must not read as the edit taken back.
        public static string? AnEditThenAResetBeforeTheHandlerExistsStillResetsTheHost() => Run(log =>
        {
            using var world = new World(attach: false, staging: true);
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            var fresh = GarrisonRecruitment.Read(new GarrisonSettings());
            Check(world.ClientRow(world.A).SequenceEqual(fresh) && !fresh.SequenceEqual(World.StartA),
                "the fixture needs a default row on this PC and other values on the host");
            world.Edit(world.A, 1, 150);
            world.Reset(world.A);
            world.Attach();
            world.Exchange(20, 1f);
            Check(world.HostRow(world.A)!.SequenceEqual(fresh), "the host has " + World.Show(world.HostRow(world.A)) +
                " after the staged edit and reset, not " + World.Show(fresh));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // A copy whose values equal what this PC showed for the other fief. IG made that row
        // with its defaults, the host has other values, and the copy still has to land there.
        public static string? ACopyThatEqualsThisPcsRowStillReplacesTheHostsValues() => Run(log =>
        {
            using var world = Opened();
            var local = world.ClientRow(world.B);
            Check(!local.SequenceEqual(World.StartB), "the fixture needs B to differ on the host: " + World.Show(local));
            world.SetClientRow(world.A, local);
            world.CopyRow(world.A, world.B);
            world.Exchange(20, 1f);
            Check(world.HostRow(world.B)!.SequenceEqual(local), "the host has " + World.Show(world.HostRow(world.B)) +
                " for B, not the copied " + World.Show(local));
            CheckSame(world, world.B);
            CheckSaved(world, world.B);
            return null;
        });

        // "Reset Settings" before the host has answered anything for the fief. This PC shows
        // IG's defaults before and after, and the host's saved values still have to go.
        public static string? AResetBeforeTheFirstAnswerStillReachesTheHost() => Run(log =>
        {
            using var world = new World();
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            world.Reset(world.A);
            var fresh = GarrisonRecruitment.Read(new GarrisonSettings());
            world.Exchange(20, 1f);
            Check(world.HostRow(world.A)!.SequenceEqual(fresh), "the host has " + World.Show(world.HostRow(world.A)) +
                " after the reset, not " + World.Show(fresh));
            CheckSame(world, world.A);
            CheckSaved(world, world.A);
            return null;
        });

        // The open panel is redrawn only when an answer changed the row.
        public static string? ThePanelIsRedrawnOnlyWhenTheRowChanged() => Run(log =>
        {
            using var world = Opened();
            int painted = GarrisonRecruitmentPanel.Paints;
            Check(painted == 1, "opening A redrew the panel " + painted + " times");
            world.Exchange(12, 1f);
            Check(GarrisonRecruitmentPanel.Paints == painted, "answers that changed nothing redrew the panel " +
                (GarrisonRecruitmentPanel.Paints - painted) + " times");
            world.Edit(world.A, 1, 371);
            world.Exchange(8, 1f);
            Check(world.HostRow(world.A)![0] == 371, "the 371 did not land");
            Check(GarrisonRecruitmentPanel.Paints == painted, "the player's own change redrew the panel");

            var mate = world.Clanmate("clanmate");
            world.SendOrder(mate, world.A, 1, 2, 1, 0);
            world.Exchange(7, 1f);
            Check(world.ClientRow(world.A)[1] == 0, "the clanmate's change did not show");
            Check(GarrisonRecruitmentPanel.Paints == painted + 1 && GarrisonRecruitmentPanel.LastTownId == "A",
                "a clanmate's change redrew the panel " + (GarrisonRecruitmentPanel.Paints - painted) + " times for " +
                (GarrisonRecruitmentPanel.LastTownId ?? "no fief"));
            return null;
        });

        // Closing the handler takes its ownership listener with it.
        public static string? ClosingTheHandlerRemovesItsOwnerListener() => Run(log =>
        {
            using var world = new World(attach: false);
            int before = TaleWorlds.CampaignSystem.CampaignEvents.OnSettlementOwnerChangedEvent.Count;
            world.Attach();
            Check(TaleWorlds.CampaignSystem.CampaignEvents.OnSettlementOwnerChangedEvent.Count == before + 1,
                "the handler did not listen for owner changes");
            world.Client!.Dispose();
            Check(TaleWorlds.CampaignSystem.CampaignEvents.OnSettlementOwnerChangedEvent.Count == before,
                "the closed handler still listens for owner changes");
            return null;
        });

        private static World Opened()
        {
            var world = new World();
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            world.Exchange(2, 0.25f);
            Check(world.ClientRow(world.A).SequenceEqual(World.StartA),
                "opening A shows " + World.Show(world.ClientRow(world.A)));
            return world;
        }

        // The player changes A's limit to 371 and the change goes out. The copy on the wire is
        // then lost, so the end state shows whether the client sent the change again.
        private static void SendChange(World world)
        {
            world.Edit(world.A, 1, 371);
            world.ClientTick(0.25f);
            var change = world.ClientLink.Unsent.LastOrDefault();
            Check(change != null && change.Field == 1 && change.Value == 371,
                "the client did not send 371: " + (change == null ? "nothing" : World.Show(change)));
            world.ClientLink.Unsent.Clear();
        }

        private static void CheckForgotten(World world)
        {
            int mark = world.ClientLink.Sent.Count;
            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);
            world.Exchange(20, 1f);
            Check(!world.ClientLink.Sent.Skip(mark).Any(o => o.TownId == "A" && o.Field == 1 && o.Value == 371),
                "the regained fief sent the old 371 again: " + string.Join(" | ", world.ClientLink.Sent.Skip(mark).Select(World.Show)));
            CheckSame(world, world.A);
            Check(world.HostRow(world.A)![0] == 336, "the host ended on " + world.HostRow(world.A)![0]);
        }

        private static void CheckSame(World world, Town town)
        {
            var host = world.HostRow(town);
            var client = world.ClientRow(town);
            Check(host != null && client.SequenceEqual(host), town.Settlement.StringId + " shows " + World.Show(client) +
                " on the client but the host has " + World.Show(host));
        }

        private static void CheckSaved(World world, Town town)
        {
            var host = world.HostRow(town);
            var saved = world.Saved(town);
            Check(host != null && saved != null && saved.SequenceEqual(host), town.Settlement.StringId +
                " has host row " + World.Show(host) + " but the saved record is " + (world.SavedRecord(town) ?? "missing"));
        }

        private static void Check(bool ok, string problem)
        {
            if (!ok)
                throw new CheckFailed(problem);
        }

        // Runs a case with the handlers' console lines in the trace, and turns a failed check or
        // any exception into the returned text.
        private static string? Run(Func<TextWriter, string?> body, string? name = null)
        {
            var trace = new StringWriter();
            var console = Console.Out;
            Console.SetOut(trace);
            string? problem;
            try
            {
                problem = body(trace);
            }
            catch (CheckFailed failed)
            {
                problem = failed.Message;
            }
            catch (Exception error)
            {
                problem = error.ToString();
            }
            finally
            {
                Console.SetOut(console);
            }
            if (problem == null)
                return null;
            return (name == null ? "" : name + ": ") + problem + Environment.NewLine + trace;
        }
    }
}
