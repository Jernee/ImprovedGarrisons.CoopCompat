using System.Text;
using CoodszCoopCompat;
using Order = CoodszCoopCompat.GarrisonRecruitmentLedger.Order;

namespace ImprovedGarrisons.CoopCompat.Tests;

// Random play over a slow, ordered link: the player edits three fiefs and moves the panel around,
// a clanmate edits too, the host stalls now and then. Every run uses a fixed seed, so a failure
// names the seed and prints the whole run.
public sealed class GarrisonRecruitmentRandomPlayTests
{
    private const int Runs = 1500;

    [Fact]
    public void Alone_every_last_edit_reaches_the_host() => RunAll(Play.Alone);

    [Fact]
    public void With_a_clanmate_on_other_settings_both_players_keep_their_values() => RunAll(Play.OtherSettings);

    [Fact]
    public void With_a_clanmate_on_the_same_settings_an_edit_only_loses_to_a_newer_clanmate_value() =>
        RunAll(Play.SameSettings);

    private static void RunAll(Play play)
    {
        for (int seed = 1; seed <= Runs; seed++)
        {
            var problem = RandomPlay.Run(seed, play, out var trace);
            Assert.True(problem == null, $"seed {seed}, {play}: {problem}\n{trace}");
        }
    }
}

internal enum Play { Alone, OtherSettings, SameSettings }

internal static class RandomPlay
{
    private static readonly string[] Towns = { "A", "B", "C" };
    private static readonly int[] LimitChoices = { 300, 336, 371, 390, 400, 410 };
    private const int None = GarrisonRecruitmentLedger.None;

    internal static string? Run(int seed, Play play, out string trace)
    {
        var rng = new Random(seed * 7919 + (int)play);
        var host = new RecruitmentHost();
        host.Set("A", 336, 1, 1, 1, 0, 0, 0, 1);
        host.Set("B", 270, 0, 1, 1, 0, 0, 0, 1);
        host.Set("C", 400, 1, 0, 1, 0, 0, 0, 0);
        var player = new RecruitmentPlayer { Active = "A" };
        var log = new StringBuilder();
        int step = 0;
        void Log(string line) => log.Append('[').Append(step).Append("] ").AppendLine(line);

        int[] playerFields = play == Play.OtherSettings ? new[] { 1, 2 } : new[] { 1, 2, 3 };
        int[] mateFields = play == Play.OtherSettings ? new[] { 3, 4 } : new[] { 1, 2, 3 };

        // The wire: ordered both ways, each message a few steps late.
        var up = new Queue<(int Due, Order Order)>();
        var down = new Queue<(int Due, RecruitmentAnswer Answer)>();
        int upDue = 0, downDue = 0, pumped = 0, stalledUntil = 0;
        // Answers wait here until the player's next tick, like the game does it.
        var inbox = new List<RecruitmentAnswer>();

        // What the checks know.
        var wanted = new Dictionary<(string, int), int>();          // the player's last pick
        var mateWanted = new Dictionary<(string, int), int>();      // the clanmate's last write
        var mateVersions = new Dictionary<(string, int), int>();    // host version of that write
        var seen = new Dictionary<string, RecruitmentAnswer>();     // last answer the player handled
        var chainVersion = new Dictionary<(string, int), int>();    // host version the edit started from
        var chainValue = new Dictionary<(string, int), int>();      // host value the edit started from
        var unbound = new HashSet<(string, int)>();                 // edit started before any answer
        var before = new Dictionary<(string, int), int>();          // what the panel showed before it
        // Reset or copy: starts from the first answer to a question asked after it. The value
        // is the highest order number sent before the swap.
        var rebind = new Dictionary<(string, int), int>();
        // Values the player already sent for the setting in this run of edits. The host showing
        // one of them counts as the player's own, even when a clanmate picked the same value.
        var ownSent = new Dictionary<(string, int), HashSet<int>>();
        var firstSends = new HashSet<int>();
        string? problem = null;

        host.Applied = (town, field, from, to, peer) =>
        {
            Log($"host wrote {town} f{field} {from}->{to} for {(peer == RecruitmentGame.PlayerPeer ? "player" : "mate")}");
        };

        void Edit(string town, int field, int value)
        {
            var key = (town, field);
            int from = player.Row(town)[field - 1];
            if (from == value) return;
            bool open = player.Ledger.Wants(town) is { } wants && wants[field - 1] != None;
            if (!open)
            {
                before[key] = from;
                ownSent[key] = new HashSet<int>();
                if (seen.TryGetValue(town, out var last))
                {
                    chainVersion[key] = last.Versions[field - 1];
                    chainValue[key] = last.Values[field - 1];
                    unbound.Remove(key);
                }
                else
                {
                    chainVersion.Remove(key);
                    chainValue.Remove(key);
                    unbound.Add(key);
                }
            }
            Log($"player edit {town} f{field} {from}->{value}");
            // Before the host has described the fief the panel shows what this PC had. Putting
            // a setting back to that is not a wish, so the host's value stands.
            if (unbound.Contains(key) && value == before[key])
            {
                wanted.Remove(key);
                unbound.Remove(key);
            }
            else
                wanted[key] = value;
            player.Edit(town, field, value);
        }

        // A reset or a copy: the whole row is replaced, whatever this PC or the host had.
        void Swap(string town, int[] values)
        {
            Log($"player swaps {town} to {string.Join(",", values)}");
            for (int field = 1; field <= values.Length; field++)
            {
                var key = (town, field);
                wanted[key] = values[field - 1];
                unbound.Remove(key);
                chainValue.Remove(key);
                chainVersion.Remove(key);
                rebind[key] = player.Sent.Count == 0 ? 0 : player.Sent.Max(o => o.Sequence);
                if (!ownSent.ContainsKey(key)) ownSent[key] = new HashSet<int>();
            }
            player.Swap(town, values);
        }

        void Check(Order order)
        {
            Log($"player sent {order.TownId} #{order.Sequence} f{order.Field} {order.Expected}->{order.Value}");
            if (order.Field == 0 || !firstSends.Add(order.Sequence) || problem != null) return;
            var key = (order.TownId, order.Field);
            int shown = player.Row(order.TownId)[order.Field - 1];
            if (order.Value != shown)
                problem = $"sent {order.TownId} f{order.Field} value {order.Value} while the panel shows {shown}";
            else if (!wanted.ContainsKey(key))
                problem = $"sent {order.TownId} f{order.Field} although the player never edited it";
            else if (!chainValue.TryGetValue(key, out int start))
                problem = $"sent {order.TownId} f{order.Field} before the host described the fief";
            else if (order.Expected != start && !ownSent[key].Contains(order.Expected))
                problem = $"sent {order.TownId} f{order.Field} from {order.Expected}, but the edit started from {start}";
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
                    {
                        chainVersion[key] = answer.Versions[key.Item2 - 1];
                        chainValue[key] = answer.Values[key.Item2 - 1];
                    }
                    unbound.Remove(key);
                }
                foreach (var key in rebind.Where(k => k.Key.Item1 == answer.TownId && answer.Sequence > k.Value)
                             .Select(k => k.Key).ToArray())
                {
                    chainVersion[key] = answer.Versions[key.Item2 - 1];
                    chainValue[key] = answer.Values[key.Item2 - 1];
                    rebind.Remove(key);
                }
                seen[answer.TownId] = answer;
                player.Receive(answer);
            }
            inbox.Clear();
            player.Tick(dt);
            for (; pumped < player.Sent.Count; pumped++)
            {
                Check(player.Sent[pumped]);
                upDue = Math.Max(upDue, step + rng.Next(0, 4));
                up.Enqueue((upDue, player.Sent[pumped]));
            }
        }

        void Wire(bool everything)
        {
            while (up.Count > 0 && (everything || up.Peek().Due <= step))
                host.Receive(RecruitmentGame.PlayerPeer, up.Dequeue().Order);
            if (everything || (step >= stalledUntil && rng.Next(3) != 0))
                foreach (var (peer, answer) in host.Tick())
                {
                    if (peer != RecruitmentGame.PlayerPeer) continue;
                    downDue = Math.Max(downDue, step + (everything ? 0 : rng.Next(0, 4)));
                    down.Enqueue((downDue, answer));
                }
            while (down.Count > 0 && (everything || down.Peek().Due <= step))
                inbox.Add(down.Dequeue().Answer);
        }

        int steps = rng.Next(10, 90);
        for (step = 1; step <= steps && problem == null; step++)
        {
            int roll = rng.Next(100);
            if (roll < 28)
            {
                string town = Towns[rng.Next(Towns.Length)];
                int field = playerFields[rng.Next(playerFields.Length)];
                int value = field == 1 ? LimitChoices[rng.Next(LimitChoices.Length)] : 1 - player.Row(town)[field - 1];
                Edit(town, field, value);
            }
            else if (roll < 38)
            {
                int pick = rng.Next(Towns.Length + 1);
                player.Active = pick == Towns.Length ? null : Towns[pick];
                Log($"panel on {player.Active ?? "nothing"}");
            }
            else if (roll < 48 && play != Play.Alone)
            {
                string town = Towns[rng.Next(Towns.Length)];
                int field = mateFields[rng.Next(mateFields.Length)];
                int current = host.Row(town)[field - 1];
                int value = field == 1 ? LimitChoices[rng.Next(LimitChoices.Length)] : 1 - current;
                if (value != current)
                {
                    host.WriteAsClanmate(town, field, value);
                    mateWanted[(town, field)] = value;
                    mateVersions[(town, field)] = host.Version(town, field);
                }
            }
            else if (roll < 51 && play != Play.OtherSettings)
            {
                // Reset one fief to this PC's defaults, or copy another fief's row onto it.
                string town = Towns[rng.Next(Towns.Length)];
                string source = Towns[rng.Next(Towns.Length)];
                var values = source == town ? new[] { 100, 0, 1, 1, 0, 0, 0, 0 } : (int[])player.Row(source).Clone();
                Swap(town, values);
            }
            else if (roll < 53)
            {
                stalledUntil = step + rng.Next(5, 40);
                Log($"host stalls until {stalledUntil}");
            }
            else
            {
                float dt = rng.Next(6) switch { 0 => 0.25f, 1 => 0.25f, 2 => 0.5f, 3 => 1f, 4 => 3.1f, _ => 5.1f };
                PlayerTick(dt);
            }
            Wire(everything: false);
        }

        // No more edits. Every fief gets the panel long enough for copies and questions to finish.
        for (int pass = 0; pass < 2 && problem == null; pass++)
            foreach (var town in Towns)
            {
                player.Active = town;
                Log($"settle on {town}");
                for (int i = 0; i < 60 && problem == null; i++)
                {
                    step++;
                    Wire(everything: true);
                    PlayerTick(1f);
                }
            }
        Wire(everything: true);
        PlayerTick(1f);

        trace = log.ToString();
        if (problem != null) return problem;

        foreach (var town in Towns)
        {
            var hostRow = host.Row(town);
            var row = player.Row(town);
            if (player.Ledger.Wants(town) is { } wants && wants.Any(w => w != None))
                return $"{town} still has an edit waiting: {string.Join(",", wants)}";
            for (int field = 1; field <= hostRow.Length; field++)
            {
                var key = (town, field);
                int value = hostRow[field - 1];
                if (row[field - 1] != value)
                    return $"{town} f{field} shows {row[field - 1]} but the host has {value}";
                bool edited = wanted.TryGetValue(key, out int want);
                bool mateEdited = mateWanted.TryGetValue(key, out int mateWant);
                if (play == Play.OtherSettings && mateEdited && value != mateWant)
                    return $"{town} f{field}: the clanmate set {mateWant} but the host has {value}";
                if (!edited || value == want) continue;
                // The edit did not land. That is only right when a clanmate wrote the setting
                // after the value the edit started from.
                bool beaten = mateVersions.TryGetValue(key, out int mateVersion) &&
                              chainVersion.TryGetValue(key, out int started) && mateVersion > started;
                if (!beaten)
                    return $"{town} f{field}: the player wanted {want}, the host has {value}, and no clanmate wrote it since";
            }
        }
        return null;
    }
}
