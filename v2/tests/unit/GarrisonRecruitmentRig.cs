using CoodszCoopCompat;
using Order = CoodszCoopCompat.GarrisonRecruitmentLedger.Order;

namespace ImprovedGarrisons.CoopCompat.Tests;

// The host's answer to an order: the fief's row and the order's sequence.
internal sealed record RecruitmentAnswer(string TownId, int Sequence, int[] Values, int[] Versions);

// The dedicated server's side of the recruitment sync without the game. It follows
// GarrisonRecruitmentServer step by step and uses the same rules from GarrisonRecruitmentSync.
internal sealed class RecruitmentHost
{
    private readonly Dictionary<string, int[]> _rows = new();
    // How many times each setting was written, so a test can tell which answer saw which write.
    private readonly Dictionary<string, int[]> _versions = new();
    private readonly List<(int Peer, Order Order)> _waiting = new();
    private readonly Dictionary<(int Peer, string Town), int> _last = new();

    // The highest new limit the host takes. The real server works it out from IG.
    internal int LimitBound = int.MaxValue;

    // Called for every change the host writes: town, field, old value, new value, peer.
    internal Action<string, int, int, int, int>? Applied;

    internal void Set(string town, params int[] values)
    {
        _rows[town] = (int[])values.Clone();
        _versions[town] = new int[values.Length];
    }

    internal int[] Row(string town) => (int[])_rows[town].Clone();

    internal int Version(string town, int field) => _versions[town][field - 1];

    // A clanmate's change lands. Their client sends it from the value the host has right now,
    // so the host always applies it.
    internal void WriteAsClanmate(string town, int field, int value)
    {
        var values = _rows[town];
        int old = values[field - 1];
        if (old == value) return;
        values[field - 1] = value;
        _versions[town][field - 1]++;
        Applied?.Invoke(town, field, old, value, RecruitmentGame.MatePeer);
    }

    // The server keeps the newest order per connection and fief until its next tick.
    internal void Receive(int peer, Order order)
    {
        int at = _waiting.FindIndex(w => w.Peer == peer && w.Order.TownId == order.TownId);
        if (at < 0)
        {
            _waiting.Add((peer, order));
            return;
        }
        if (GarrisonRecruitmentSync.KeepsWaitingOrder(_waiting[at].Order.Sequence, order.Sequence)) return;
        _waiting[at] = (peer, order);
    }

    // One server tick. Returns the answers with the peer each one goes to.
    internal List<(int Peer, RecruitmentAnswer Answer)> Tick()
    {
        var answers = new List<(int, RecruitmentAnswer)>();
        var orders = _waiting.ToArray();
        _waiting.Clear();
        foreach (var (peer, order) in orders)
        {
            if (!_rows.TryGetValue(order.TownId, out var values)) continue;
            var key = (peer, order.TownId);
            int last = _last.TryGetValue(key, out var seen) ? seen : 0;
            bool duplicate = GarrisonRecruitmentSync.IsDuplicateSequence(last, order.Sequence);
            if ((order.Field != 1 || GarrisonRecruitmentSync.TakesLimit(order.Value, LimitBound, 0)) &&
                GarrisonRecruitmentSync.Applies(values, order.Field, order.Expected, duplicate))
            {
                int old = values[order.Field - 1];
                values[order.Field - 1] = order.Value;
                _versions[order.TownId][order.Field - 1]++;
                Applied?.Invoke(order.TownId, order.Field, old, order.Value, peer);
            }
            if (order.Sequence > last) _last[key] = order.Sequence;
            answers.Add((peer, new RecruitmentAnswer(order.TownId, order.Sequence, (int[])values.Clone(),
                (int[])_versions[order.TownId].Clone())));
        }
        return answers;
    }
}

// The player's side: the ledger plus the settings rows on this PC, the way
// GarrisonRecruitmentClient connects them in the game.
internal sealed class RecruitmentPlayer
{
    internal readonly GarrisonRecruitmentLedger Ledger = new();
    private readonly Dictionary<string, int[]> _rows = new();
    // The fief the panel shows, or null with the panel closed on the map.
    internal string? Active;
    internal readonly List<Order> Sent = new();
    // Times the panel had to be redrawn because a host value changed the row.
    internal int Paints;
    // Edits the host's newer value replaced.
    internal int Dropped;

    // The row before the host has answered holds whatever this PC had: IG's defaults.
    internal int[] Row(string town)
    {
        if (!_rows.TryGetValue(town, out var row))
            _rows[town] = row = new[] { 100, 0, 1, 1, 0, 0, 0, 0 };
        return row;
    }

    // What the IG hook reports: the row is written first, then the edit is noted.
    internal void Edit(string town, int field, int value)
    {
        var row = Row(town);
        int from = row[field - 1];
        row[field - 1] = value;
        Ledger.NoteEdit(town, field, from, value);
    }

    // What "Reset Settings" and the copy buttons do: the fief gets a whole new row, and the
    // hook reports all eight settings as wanted, whatever this PC showed before.
    internal void Swap(string town, params int[] values)
    {
        var row = Row(town);
        for (int field = 1; field <= values.Length; field++)
        {
            row[field - 1] = values[field - 1];
            Ledger.NoteSet(town, field, values[field - 1]);
        }
    }

    // A value left on this PC by an earlier session. Nobody edited it.
    internal void Leftover(string town, int field, int value) => Row(town)[field - 1] = value;

    internal List<Order> Tick(float dt)
    {
        var orders = new List<Order>();
        Ledger.Tick(dt, Active, orders);
        Sent.AddRange(orders);
        return orders;
    }

    internal void Receive(RecruitmentAnswer answer)
    {
        var values = Ledger.Receive(answer.TownId, answer.Sequence, answer.Values, out bool dropped);
        if (values == null) return;
        if (dropped) Dropped++;
        var row = Row(answer.TownId);
        bool changed = false;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] == GarrisonRecruitmentLedger.None || values[i] == row[i]) continue;
            row[i] = values[i];
            changed = true;
        }
        if (changed) Paints++;
    }

    internal Order[] Changes() => Sent.Where(o => o.Field > 0).ToArray();
}

// A player and a host with the wire between them under the test's control.
internal sealed class RecruitmentGame
{
    internal const int PlayerPeer = 1;
    internal const int MatePeer = 2;
    internal readonly RecruitmentHost Host = new();
    internal readonly RecruitmentPlayer Player = new();

    internal RecruitmentGame()
    {
        Host.Set("A", 336, 1, 1, 1, 0, 0, 0, 1);
        Host.Set("B", 270, 0, 1, 1, 0, 0, 0, 1);
        Player.Active = "A";
    }

    // The player's tick. The orders it sent are returned and not delivered yet.
    internal List<Order> Tick(float dt = 0.25f) => Player.Tick(dt);

    // The host receives these orders and ticks. The answers are returned and not delivered yet.
    internal List<RecruitmentAnswer> Serve(IEnumerable<Order> orders)
    {
        foreach (var order in orders) Host.Receive(PlayerPeer, order);
        return Host.Tick().Where(a => a.Peer == PlayerPeer).Select(a => a.Answer).ToList();
    }

    internal void Answer(IEnumerable<RecruitmentAnswer> answers)
    {
        foreach (var answer in answers) Player.Receive(answer);
    }

    // One full exchange: the player ticks, the host handles what was sent, the answers come back.
    internal void Round(float dt = 0.25f) => Answer(Serve(Tick(dt)));

    // Rounds until nothing is left to send, with the panel on each fief in turn.
    internal void Settle(params string[] towns)
    {
        foreach (var town in towns.Length == 0 ? new[] { "A", "B" } : towns)
        {
            Player.Active = town;
            for (int i = 0; i < 40; i++) Round(1f);
        }
    }

    // A clanmate's change lands on the host.
    internal void Mate(string town, int field, int value) => Host.WriteAsClanmate(town, field, value);
}
