using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImprovedGarrisons.ImprovedGarrisonsUI;
using TaleWorlds.CampaignSystem.Settlements;

namespace CoodszCoopCompat.Harness
{
    // Random play with the real client and server over a slow, ordered link. The player edits
    // three fiefs, resets them, copies one onto another and moves the panel and the hero around.
    // A clanmate edits through the real server too, and the host stalls now and then. In some
    // runs the player starts editing before the handler exists, and in some runs one fief has
    // no stored row and a high limit from the host's IG config. A fixed seed replays the run.
    internal static class RandomSession
    {
        private static readonly int[] LimitChoices = { 300, 336, 371, 390, 400, 410 };
        private const int None = GarrisonRecruitmentLedger.None;
        private const int HighLimit = 5000;

        // play 0: the player alone. 1: a clanmate edits other settings. 2: both edit the same ones.
        internal static string? Run(int seed, int play, TextWriter log)
        {
            if (play < 0 || play > 2)
                return "play must be 0, 1 or 2, got " + play;
            var rng = new Random(seed * 7919 + play);
            bool late = rng.Next(3) == 0;
            bool highUnset = rng.Next(3) == 0;
            using var world = new World(attach: !late, staging: late);
            var towns = world.Towns;
            int step = 0;
            void Log(string line) => log.WriteLine("[" + step + "] " + line);

            // Fief C has no stored row on the host. The host uses its config's limit for it.
            bool limitTouched = false;
            if (highUnset)
            {
                world.DropHostRow(world.C);
                world.HostIg.UnsetLimit = HighLimit;
                Log("C has no host row and an unset limit of " + HighLimit);
            }

            int[] playerFields = play == 1 ? new[] { 1, 2 } : new[] { 1, 2, 3 };
            int[] mateFields = play == 1 ? new[] { 3, 4 } : new[] { 1, 2, 3 };
            var mate = world.Clanmate("clanmate");
            int mateSequence = 0;
            // The server keeps one order per connection and fief between its ticks.
            var mateWaiting = new HashSet<string>();

            // The wire: ordered both ways, each message a few steps late.
            var up = new Queue<(int Due, GarrisonRecruitmentOrder Order)>();
            var down = new Queue<(int Due, GarrisonRecruitmentState State)>();
            int upDue = 0;
            int downDue = 0;
            int stalledUntil = 0;
            // Answers the client received. It handles them at its next tick.
            var inbox = new List<GarrisonRecruitmentState>();

            // What the checks know.
            var wanted = new Dictionary<(string, int), int>();      // the player's last pick
            var mateWanted = new Dictionary<(string, int), int>();  // the clanmate's last order
            var seen = new Dictionary<string, int[]>();             // last host row the client handled
            var chainValue = new Dictionary<(string, int), int>();  // host value the edit started from
            var unbound = new HashSet<(string, int)>();             // edit started before any answer
            var before = new Dictionary<(string, int), int>();      // what the row showed before it
            // Reset or copy: starts from the first answer to a question asked after it. The value
            // is the highest order number sent before the swap.
            var rebind = new Dictionary<(string, int), int>();
            // Settings with an edit staged before the handler exists.
            var staged = new HashSet<(string, int)>();
            var hostWrote = new HashSet<string>();
            // Values the player already sent for the setting in this run of edits. The host showing
            // one of them counts as the player's own, even when a clanmate picked the same value.
            var ownSent = new Dictionary<(string, int), HashSet<int>>();
            var firstSends = new HashSet<int>();
            string? problem = null;

            world.Stand(world.A);
            world.Panel(world.A, UiState.Expanded);

            bool Open((string, int) key)
            {
                if (world.Client == null)
                    return staged.Contains(key);
                var wants = world.Ledger.Wants(key.Item1);
                return wants != null && wants[key.Item2 - 1] != None;
            }

            void Edit(Town town, int field, int value)
            {
                string id = town.Settlement.StringId;
                var key = (id, field);
                int from = world.ClientRow(town)[field - 1];
                if (from == value)
                    return;
                if (!Open(key))
                {
                    before[key] = from;
                    ownSent[key] = new HashSet<int>();
                    if (seen.TryGetValue(id, out var last))
                    {
                        chainValue[key] = last[field - 1];
                        unbound.Remove(key);
                    }
                    else
                    {
                        chainValue.Remove(key);
                        unbound.Add(key);
                    }
                }
                Log("player edit " + id + " f" + field + " " + from + "->" + value);
                if (id == "C" && field == 1)
                    limitTouched = true;
                // Before the host has described the fief the row shows what this PC had. Putting
                // a setting back to that is not a wish, so the host's value stands.
                if (unbound.Contains(key) && value == before[key])
                {
                    wanted.Remove(key);
                    unbound.Remove(key);
                    staged.Remove(key);
                }
                else
                {
                    wanted[key] = value;
                    if (world.Client == null)
                        staged.Add(key);
                }
                world.Edit(town, field, value);
            }

            // A reset or a copy: the whole row is replaced, whatever this PC or the host had.
            void Swap(Town town, Town? source)
            {
                string id = town.Settlement.StringId;
                if (source == null)
                    world.Reset(town);
                else
                    world.CopyRow(source, town);
                var values = world.ClientRow(town);
                Log("player " + (source == null ? "resets " + id : "copies " + source.Settlement.StringId + " onto " + id) +
                    ": " + World.Show(values));
                if (id == "C")
                    limitTouched = true;
                int sent = world.ClientLink.Sent.Count == 0 ? 0 : world.ClientLink.Sent.Max(o => o.Sequence);
                for (int field = 1; field <= values.Length; field++)
                {
                    var key = (id, field);
                    wanted[key] = values[field - 1];
                    unbound.Remove(key);
                    chainValue.Remove(key);
                    rebind[key] = sent;
                    if (world.Client == null)
                        staged.Add(key);
                    if (!ownSent.ContainsKey(key))
                        ownSent[key] = new HashSet<int>();
                }
            }

            // Every change the client sends for the first time carries what the row shows, for a
            // setting the player edited, from the host value the edit started from (or from a
            // value the player sent earlier in the same run of edits).
            void Check(GarrisonRecruitmentOrder order)
            {
                if (order.Field == 0 || !firstSends.Add(order.Sequence) || problem != null)
                    return;
                var key = (order.TownId, order.Field);
                var town = towns.First(t => t.Settlement.StringId == order.TownId);
                int shown = world.ClientRow(town)[order.Field - 1];
                if (order.Value != shown)
                    problem = "sent " + World.Show(order) + " while the row shows " + shown;
                else if (!wanted.ContainsKey(key))
                    problem = "sent " + World.Show(order) + " although the player never edited it";
                else if (!chainValue.TryGetValue(key, out int start))
                    problem = "sent " + World.Show(order) + " before the host described the fief";
                else if (order.Expected != start && !ownSent[key].Contains(order.Expected))
                    problem = "sent " + World.Show(order) + " but the edit started from " + start;
                else
                    ownSent[key].Add(order.Value);
            }

            void PlayerTick(float dt)
            {
                foreach (var answer in inbox)
                {
                    // An edit made before the host ever described the fief starts from this answer.
                    foreach (var key in unbound.Where(k => k.Item1 == answer.TownId).ToArray())
                    {
                        if (!seen.ContainsKey(answer.TownId))
                            chainValue[key] = answer.Values[key.Item2 - 1];
                        unbound.Remove(key);
                    }
                    foreach (var key in rebind.Where(k => k.Key.Item1 == answer.TownId && answer.Sequence > k.Value)
                                 .Select(k => k.Key).ToArray())
                    {
                        chainValue[key] = answer.Values[key.Item2 - 1];
                        rebind.Remove(key);
                    }
                    seen[answer.TownId] = answer.Values;
                }
                inbox.Clear();
                world.ClientTick(dt);
                while (world.ClientLink.Unsent.Count > 0)
                {
                    var order = world.ClientLink.Unsent.Dequeue();
                    Log("player sent " + World.Show(order));
                    Check(order);
                    upDue = Math.Max(upDue, step + rng.Next(0, 4));
                    up.Enqueue((upDue, order));
                }
            }

            void Wire(bool everything)
            {
                while (up.Count > 0 && (everything || up.Peek().Due <= step))
                    world.Deliver(up.Dequeue().Order);
                if (everything || (step >= stalledUntil && rng.Next(3) != 0))
                {
                    var rows = towns.Select(world.HostEffective).ToArray();
                    var answers = world.HostTick();
                    mateWaiting.Clear();
                    for (int i = 0; i < towns.Length; i++)
                    {
                        var row = world.HostEffective(towns[i]);
                        if (row.SequenceEqual(rows[i]))
                            continue;
                        hostWrote.Add(towns[i].Settlement.StringId);
                        Log("host row " + towns[i].Settlement.StringId + " now " + World.Show(row));
                    }
                    foreach (var (peer, state) in answers)
                    {
                        if (peer != world.Peer)
                            continue;
                        downDue = Math.Max(downDue, step + (everything ? 0 : rng.Next(0, 4)));
                        down.Enqueue((downDue, state));
                    }
                }
                while (down.Count > 0 && (everything || down.Peek().Due <= step))
                {
                    var state = down.Dequeue().State;
                    Log("player got " + state.TownId + " #" + state.Sequence + " " + World.Show(state.Values));
                    world.Answer(state);
                    inbox.Add(state);
                }
            }

            void RandomEdit()
            {
                var town = towns[rng.Next(towns.Length)];
                int field = playerFields[rng.Next(playerFields.Length)];
                int value = field == 1
                    ? LimitChoices[rng.Next(LimitChoices.Length)]
                    : 1 - world.ClientRow(town)[field - 1];
                Edit(town, field, value);
            }

            void RandomSwap()
            {
                var town = towns[rng.Next(towns.Length)];
                var source = towns[rng.Next(towns.Length)];
                Swap(town, source == town ? null : source);
            }

            if (late)
            {
                // Input before the handler exists, in the window where it is kept.
                int early = rng.Next(1, 5);
                for (int i = 0; i < early; i++)
                {
                    if (play != 1 && rng.Next(3) == 0)
                        RandomSwap();
                    else
                        RandomEdit();
                }
                world.Attach();
                Log("handler attached");
            }

            int steps = rng.Next(10, 90);
            for (step = 1; step <= steps && problem == null; step++)
            {
                int roll = rng.Next(100);
                if (roll < 26)
                {
                    RandomEdit();
                }
                else if (roll < 29 && play != 1)
                {
                    RandomSwap();
                }
                else if (roll < 33)
                {
                    int pick = rng.Next(towns.Length + 1);
                    var state = rng.Next(3) == 0 ? UiState.Retracted : UiState.Expanded;
                    world.Panel(pick == towns.Length ? null : towns[pick], state);
                    Log("panel " + state + " on " + (pick == towns.Length ? "nothing" : towns[pick].Settlement.StringId) +
                        ", on screen " + world.OnScreen());
                }
                else if (roll < 38)
                {
                    int pick = rng.Next(towns.Length + 1);
                    world.Stand(pick == towns.Length ? null : towns[pick]);
                    Log("hero in " + (pick == towns.Length ? "nothing" : towns[pick].Settlement.StringId) +
                        ", on screen " + world.OnScreen());
                }
                else if (roll < 48 && play != 0)
                {
                    var town = towns[rng.Next(towns.Length)];
                    string id = town.Settlement.StringId;
                    int field = mateFields[rng.Next(mateFields.Length)];
                    int current = world.HostEffective(town)[field - 1];
                    int value = field == 1 ? LimitChoices[rng.Next(LimitChoices.Length)] : 1 - current;
                    if (value != current && !mateWaiting.Contains(id))
                    {
                        var order = new GarrisonRecruitmentOrder
                        {
                            TownId = id,
                            Sequence = ++mateSequence,
                            Field = field,
                            Expected = current,
                            Value = value
                        };
                        Log("clanmate sent " + World.Show(order));
                        world.Deliver(order, mate);
                        mateWaiting.Add(id);
                        mateWanted[(id, field)] = value;
                        if (id == "C" && field == 1)
                            limitTouched = true;
                    }
                }
                else if (roll < 53)
                {
                    stalledUntil = step + rng.Next(5, 40);
                    Log("host stalls until " + stalledUntil);
                }
                else
                {
                    float dt = rng.Next(6) switch
                    {
                        0 => 0.25f,
                        1 => 0.25f,
                        2 => 0.5f,
                        3 => 1f,
                        4 => 3.1f,
                        _ => 5.1f
                    };
                    PlayerTick(dt);
                }
                Wire(everything: false);
            }

            // No more edits. Every fief gets the panel long enough for copies and questions to finish.
            for (int pass = 0; pass < 2 && problem == null; pass++)
            {
                foreach (var town in towns)
                {
                    world.Panel(town, UiState.Expanded);
                    Log("settle on " + town.Settlement.StringId);
                    for (int i = 0; i < 60 && problem == null; i++)
                    {
                        step++;
                        Wire(everything: true);
                        PlayerTick(1f);
                    }
                }
            }
            if (problem != null)
                return problem;
            Wire(everything: true);
            PlayerTick(1f);
            if (problem != null)
                return problem;

            foreach (var town in towns)
            {
                string id = town.Settlement.StringId;
                var hostRow = world.HostEffective(town);
                var row = world.ClientRow(town);
                if (world.Ledger.Wants(id) is { } wants && wants.Any(w => w != None))
                    return id + " still has an edit waiting: " + World.Show(wants);
                for (int field = 1; field <= hostRow.Length; field++)
                {
                    var key = (id, field);
                    int value = hostRow[field - 1];
                    if (row[field - 1] != value)
                        return id + " f" + field + " shows " + row[field - 1] + " on the client but the host has " + value;
                    if (play != 2 && wanted.TryGetValue(key, out int want) && value != want)
                        return id + " f" + field + ": the player wanted " + want + " but the host has " + value;
                    if (play == 1 && mateWanted.TryGetValue(key, out int mateWant) && value != mateWant)
                        return id + " f" + field + ": the clanmate set " + mateWant + " but the host has " + value;
                }
                // A change of another setting must never rewrite a limit nobody touched.
                if (id == "C" && highUnset && !limitTouched && hostRow[0] != HighLimit)
                    return "nobody changed C's limit, but the host has " + hostRow[0] + " instead of " + HighLimit;
                var saved = world.Saved(town);
                if (hostWrote.Contains(id) && (saved == null || !saved.SequenceEqual(hostRow)))
                    return id + ": the host row is " + World.Show(hostRow) + " but the saved record is " +
                        (world.SavedRecord(town) ?? "missing");
                if (!hostWrote.Contains(id) && world.SavedRecord(town) != null)
                    return id + ": the host never wrote it but it has a saved record " + world.SavedRecord(town);
            }
            return null;
        }
    }
}
