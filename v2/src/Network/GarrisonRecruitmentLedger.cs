#if !COOP_COMPAT_SERVER
using System;
using System.Collections.Generic;

namespace CoodszCoopCompat;

// What the player still wants to change in their fiefs' recruitment settings, and what the host
// last said about each fief. No game or network types, so the tests run every rule without
// Bannerlord.
//
// Every setting follows one rule. A change is sent with the host value the player was looking at
// when they made it, and the host only applies it while it still has that value. If the host
// shows another value first, a clanmate got there before the player. The change is dropped and
// the panel shows the clanmate's value. A change made on top of the player's own earlier change
// goes out once that one has landed.
//
// One order per fief is on the wire at a time. The host keeps only the newest order per fief
// between its ticks, so a second order sent early would replace the first.
internal sealed class GarrisonRecruitmentLedger
{
    internal const int None = -1;
    internal const int MaxChangeRetries = 5;
    internal const float RetrySeconds = 3f;
    internal const float RefreshSeconds = 5f;
    internal const float MaxProbeRetrySeconds = 30f;
    private static readonly int Size = GarrisonRecruitmentRules.Names.Length;

    internal readonly struct Order
    {
        internal readonly string TownId;
        internal readonly int Sequence;
        // Zero asks for the fief's settings. A positive field changes that setting.
        internal readonly int Field;
        internal readonly int Expected;
        internal readonly int Value;

        internal Order(string townId, int sequence, int field, int expected, int value)
        {
            TownId = townId;
            Sequence = sequence;
            Field = field;
            Expected = expected;
            Value = value;
        }
    }

    private sealed class Fief
    {
        internal readonly string TownId;
        // Last row the host sent, or null before its first answer.
        internal int[]? Host;
        // Per setting, None when the player wants nothing changed. Want is the value the player
        // asked for, Root the host value that wish started from, and Before what the panel
        // showed before the player touched it.
        internal readonly int[] Want = Blank();
        internal readonly int[] Root = Blank();
        internal readonly int[] Before = Blank();
        // True for a wish that replaces whatever the host has (a reset or a copy). It starts
        // from the host's answer to a question asked after it, numbered above FreshAfter. An
        // answer already on the wire is older than the wish and could hide a clanmate's change.
        internal readonly bool[] Fresh = new bool[GarrisonRecruitmentRules.Names.Length];
        internal readonly int[] FreshAfter = new int[GarrisonRecruitmentRules.Names.Length];
        // The order waiting for an answer, and the change whose result is not known yet.
        internal Order? Sent;
        internal Order? Open;
        internal float Wait;
        internal int Retries;
        internal float Refresh;

        internal Fief(string townId) => TownId = townId;
    }

    private readonly List<Fief> _fiefs = new();
    private string? _active;
    private int _sequence;

    // True once the host has answered for any fief, which proves it runs the pack.
    internal bool HostAnswered { get; private set; }

    internal string[] Towns()
    {
        var towns = new string[_fiefs.Count];
        for (int i = 0; i < towns.Length; i++) towns[i] = _fiefs[i].TownId;
        return towns;
    }

    // The values the player still wants for a fief, None where nothing is wanted.
    internal int[]? Wants(string townId) => Find(townId) is { } fief ? (int[])fief.Want.Clone() : null;

    // The player changed a setting in the panel.
    internal void NoteEdit(string townId, int field, int from, int to)
    {
        if (string.IsNullOrEmpty(townId) || !GarrisonRecruitmentRules.Valid(field, to) || from == to) return;
        var fief = Get(townId);
        int i = field - 1;
        if (fief.Want[i] == None)
        {
            fief.Root[i] = fief.Host != null ? fief.Host[i] : None;
            fief.Before[i] = from;
        }
        fief.Want[i] = to;
        // Back where it started with nothing on the wire. There is nothing to send.
        bool open = fief.Open is { } change && change.Field == field;
        int start = fief.Root[i] != None ? fief.Root[i] : fief.Before[i];
        if (!open && to == start) Clear(fief, i);
    }

    // The player replaced a setting whatever it was before: "Reset Settings" and the copy
    // buttons swap in a whole row. What this PC showed says nothing about what the host has, so
    // the wish starts from what the host answers to a question asked from now on, and the host
    // is asked right away.
    internal void NoteSet(string townId, int field, int to)
    {
        if (string.IsNullOrEmpty(townId) || !GarrisonRecruitmentRules.Valid(field, to)) return;
        var fief = Get(townId);
        int i = field - 1;
        fief.Want[i] = to;
        fief.Root[i] = None;
        fief.Before[i] = None;
        fief.Fresh[i] = true;
        fief.FreshAfter[i] = _sequence;
        fief.Refresh = RefreshSeconds;
    }

    // The host's row for a fief arrived. Returns what belongs on the fief's row: the host value
    // for every setting the player wants nothing changed on, and None for the ones to leave
    // alone. Null when the fief is not tracked. dropped is true when an edit lost to a newer
    // host value.
    internal int[]? Receive(string townId, int sequence, int[] host, out bool dropped)
    {
        dropped = false;
        var fief = Find(townId);
        if (fief == null || host == null || host.Length != Size) return null;
        HostAnswered = true;
        fief.Host = (int[])host.Clone();

        // An answer numbered at or after the open change settles it. The host applied it,
        // refused it, or handled a later order first and ignores the change from then on.
        if (fief.Open is { } open && sequence >= open.Sequence)
        {
            int f = open.Field - 1;
            if (fief.Fresh[f])
            {
                // The player replaced the setting since. That wish starts from this answer,
                // whatever became of the earlier change.
            }
            else if (host[f] == open.Value)
                fief.Root[f] = host[f];
            else if (sequence > open.Sequence && host[f] == open.Expected)
                fief.Root[f] = open.Expected;
            else
            {
                Clear(fief, f);
                dropped = true;
            }
            fief.Open = null;
        }
        if (fief.Sent is { } sent && sequence == sent.Sequence)
        {
            fief.Sent = null;
            fief.Wait = 0;
            fief.Retries = 0;
            fief.Refresh = 0;
        }

        var row = new int[Size];
        bool again = false;
        for (int i = 0; i < Size; i++)
        {
            // A change still on the wire keeps the player's value until its own answer comes.
            bool waiting = fief.Open is { } change && change.Field == i + 1;
            if (!waiting && fief.Want[i] != None)
            {
                if (fief.Root[i] == None)
                {
                    if (fief.Fresh[i] && sequence <= fief.FreshAfter[i])
                    {
                        // Asked before the player replaced the setting. Wait for a newer answer.
                        row[i] = None;
                        again = true;
                        continue;
                    }
                    fief.Root[i] = host[i];
                    fief.Fresh[i] = false;
                }
                else if (fief.Root[i] != host[i])
                {
                    Clear(fief, i);
                    dropped = true;
                }
                if (fief.Want[i] == host[i]) Clear(fief, i);
            }
            row[i] = fief.Want[i] == None ? host[i] : None;
        }
        if (again) fief.Refresh = RefreshSeconds;
        return row;
    }

    // Moves time forward and collects the orders to send. active is the fief the player is
    // looking at. It is asked for fresh values every few seconds.
    internal void Tick(float dt, string? active, List<Order> send)
    {
        if (active != _active)
        {
            _active = active;
            // A fief that comes back on screen is asked again right away.
            if (active != null) Get(active).Refresh = RefreshSeconds;
        }

        foreach (var fief in _fiefs)
        {
            bool shown = fief.TownId == active;
            if (fief.Sent is { } sent)
            {
                // A question about a fief the player left is dropped when nothing waits on it.
                if (sent.Field == 0 && !shown && !Unsettled(fief))
                {
                    fief.Sent = null;
                    continue;
                }
                fief.Wait += dt;
                if (fief.Wait < RetryDelay(sent.Field, fief.Retries)) continue;
                fief.Wait = 0;
                fief.Retries++;
                if (sent.Field != 0 && fief.Retries > MaxChangeRetries)
                {
                    // No answer to the change. Ask what the host has. That answer settles it.
                    sent = new Order(fief.TownId, ++_sequence, 0, 0, 0);
                    fief.Sent = sent;
                    fief.Retries = 0;
                }
                send.Add(sent);
                continue;
            }

            int field = NextChange(fief);
            if (field > 0)
            {
                var change = new Order(fief.TownId, ++_sequence, field, fief.Root[field - 1], fief.Want[field - 1]);
                fief.Sent = change;
                fief.Open = change;
                fief.Wait = 0;
                fief.Retries = 0;
                send.Add(change);
                continue;
            }

            // Only the fief on screen and fiefs with an edit waiting are asked. One the host has
            // not described yet is asked right away, the others every few seconds.
            if (!shown && !Unsettled(fief)) continue;
            if (fief.Host != null && (fief.Refresh += dt) < RefreshSeconds) continue;
            var probe = new Order(fief.TownId, ++_sequence, 0, 0, 0);
            fief.Sent = probe;
            fief.Wait = 0;
            fief.Retries = 0;
            fief.Refresh = 0;
            send.Add(probe);
        }
    }

    // The player no longer owns the fief. Anything pending for it is void.
    internal void Forget(string townId)
    {
        _fiefs.RemoveAll(fief => fief.TownId == townId);
        if (_active == townId) _active = null;
    }

    // Questions back off so a host without the pack is not asked every few seconds:
    // 3, 6, 12, 24, then 30 seconds. Changes are sent again every 3 seconds.
    internal static float RetryDelay(int field, int retries)
    {
        if (field != 0) return RetrySeconds;
        int shift = Math.Min(Math.Max(retries, 0), 4);
        return Math.Min(MaxProbeRetrySeconds, RetrySeconds * (1 << shift));
    }

    private static int NextChange(Fief fief)
    {
        if (fief.Host == null || fief.Open != null) return 0;
        for (int i = 0; i < Size; i++)
            if (fief.Want[i] != None && fief.Root[i] != None && fief.Want[i] != fief.Root[i])
                return i + 1;
        return 0;
    }

    private static bool Unsettled(Fief fief)
    {
        if (fief.Open != null) return true;
        for (int i = 0; i < Size; i++)
            if (fief.Want[i] != None) return true;
        return false;
    }

    private static void Clear(Fief fief, int index)
    {
        fief.Want[index] = None;
        fief.Root[index] = None;
        fief.Before[index] = None;
        fief.Fresh[index] = false;
    }

    private Fief? Find(string townId)
    {
        foreach (var fief in _fiefs)
            if (fief.TownId == townId) return fief;
        return null;
    }

    private Fief Get(string townId)
    {
        var fief = Find(townId);
        if (fief == null)
        {
            fief = new Fief(townId);
            _fiefs.Add(fief);
        }
        return fief;
    }

    private static int[] Blank()
    {
        var values = new int[GarrisonRecruitmentRules.Names.Length];
        for (int i = 0; i < values.Length; i++) values[i] = None;
        return values;
    }
}
#endif
