#if !COOP_COMPAT_SERVER
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Common.Messaging;
#if COOP_API
using Coop.Api.Messaging;
#endif
using Common.Network;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;

namespace CoodszCoopCompat;

// The player's side of the recruitment sync. GarrisonRecruitmentLedger decides what to send and
// what the panel shows. This class only connects it to the game: the edits Improved Garrisons
// reports, the host's answers, the fief on screen and the settings rows.
public sealed class GarrisonRecruitmentClient : IHandler
{
    private struct StagedEdit
    {
        public string TownId;
        public int Field;
        public int From;
        public int To;
        // Part of a whole row swapped in by a reset or a copy. It is wanted whatever came before.
        public bool Replace;
    }

    internal static volatile GarrisonRecruitmentClient? Current;
    private static readonly List<StagedEdit> PreAttach = new();
    // True only from Begin until the first handler attaches. A later disconnect must not
    // carry panel input into the next host.
    internal static bool StageBeforeFirstAttach { get; private set; }

    private readonly IMessageBroker _broker;
    private readonly INetwork _network;
    private readonly GarrisonRecruitmentLedger _ledger = new();
    // Answers arrive on the network side. The game tick reads them in order.
    private readonly ConcurrentQueue<GarrisonRecruitmentState> _inbox = new();
    private readonly List<GarrisonRecruitmentLedger.Order> _outbox = new();
    private float _tick;
    private bool _closed;

    public GarrisonRecruitmentClient(IMessageBroker broker, INetwork network)
    {
        _broker = broker;
        _network = network;
        broker.Subscribe<GarrisonRecruitmentState>(Receive);
        Current = this;
        AcceptPreAttach();
        // Ownership can leave and return before the next Tick. Drop that fief right away.
        CampaignEvents.OnSettlementOwnerChangedEvent.AddNonSerializedListener(this,
            (settlement, open, newOwner, oldOwner, capturer, reason) =>
            {
                if (_closed || settlement == null || string.IsNullOrEmpty(settlement.StringId)) return;
                var player = Hero.MainHero?.Clan;
                if (player != null && newOwner?.Clan == player) return;
                _ledger.Forget(settlement.StringId);
            });
    }

    // Notes that arrive after IG is installed and before this handler is constructed.
    internal static void ArmFirstAttach() => StageBeforeFirstAttach = true;

    internal static void EndStagingWindow() => StageBeforeFirstAttach = false;

    internal static void CloseFirstAttach()
    {
        StageBeforeFirstAttach = false;
        ClearPreAttach();
    }

    internal static void StagePreAttach(string townId, int field, int from, int to, bool replace = false)
    {
        if (!StageBeforeFirstAttach) return;
        if (string.IsNullOrEmpty(townId) || field <= 0 || (from == to && !replace)) return;
        if (!GarrisonRecruitment.Valid(field, to)) return;
        lock (PreAttach)
            PreAttach.Add(new StagedEdit { TownId = townId, Field = field, From = from, To = to, Replace = replace });
    }

    internal static void ClearPreAttach()
    {
        lock (PreAttach) PreAttach.Clear();
    }

    private void AcceptPreAttach()
    {
        StagedEdit[] batch;
        lock (PreAttach)
        {
            batch = PreAttach.ToArray();
            PreAttach.Clear();
        }
        foreach (var edit in batch)
        {
            // A staged reset after a staged edit must not read as the edit being taken back.
            if (edit.Replace) _ledger.NoteSet(edit.TownId, edit.Field, edit.To);
            else NotePlayerEdit(edit.TownId, edit.Field, edit.From, edit.To);
        }
    }

    // An edit IG just made to a fief's row. Before a handler exists it is staged.
    internal static void Report(string townId, int field, int from, int to)
    {
        var client = Current;
        if (client == null) StagePreAttach(townId, field, from, to);
        else client.NotePlayerEdit(townId, field, from, to);
    }

    // A fief got a whole new row. "Reset Settings" swaps in a fresh row and the copy buttons a
    // copy of another fief's row. All eight settings are wanted as they are now, also the ones
    // this PC already showed: IG makes a default row for every owned fief, so what this PC
    // showed says nothing about what the host has.
    internal static void ReportRow(string townId, int[] row)
    {
        if (string.IsNullOrEmpty(townId) || townId.Length > 128) return;
        var client = Current;
        for (int i = 0; i < row.Length; i++)
        {
            if (client == null) StagePreAttach(townId, i + 1, GarrisonRecruitmentLedger.None, row[i], replace: true);
            else if (!client._closed && !global::Common.ModInformation.IsServer) client._ledger.NoteSet(townId, i + 1, row[i]);
        }
    }

    // The player changed a setting in the Improved Garrisons panel.
    internal void NotePlayerEdit(string townId, int field, int from, int to)
    {
        if (_closed || global::Common.ModInformation.IsServer) return;
        if (string.IsNullOrEmpty(townId) || townId.Length > 128) return;
        _ledger.NoteEdit(townId, field, from, to);
    }

    private void Receive(MessagePayload<GarrisonRecruitmentState> payload)
    {
        var state = payload.What;
        if (global::Common.ModInformation.IsServer || state == null || state.TownId == null || state.TownId.Length > 128 ||
            state.Values?.Length != GarrisonRecruitment.Names.Length) return;
        for (int i = 0; i < state.Values.Length; i++)
            if (!GarrisonRecruitment.Valid(i + 1, state.Values[i])) return;
        _inbox.Enqueue(state);
    }

    internal void Tick(float dt)
    {
        if (!GarrisonRecruitment.Active || (_tick += dt) < 0.2f) return;
        dt = _tick;
        _tick = 0;
        // Without a hero or clan yet, ownership cannot be judged. Keep what is tracked.
        if (Hero.MainHero?.Clan != null)
            foreach (var id in _ledger.Towns())
                if (!OwnedByPlayer(id)) _ledger.Forget(id);
        while (_inbox.TryDequeue(out var reply))
            Apply(reply);
        _outbox.Clear();
        _ledger.Tick(dt, ActiveTown()?.Settlement.StringId, _outbox);
        foreach (var order in _outbox)
            _network.SendAll(new GarrisonRecruitmentOrder {
                TownId = order.TownId, Sequence = order.Sequence, Field = order.Field,
                Expected = order.Expected, Value = order.Value
            });
    }

    // Puts the host's values on the fief's row, except where the player still has an edit out.
    private void Apply(GarrisonRecruitmentState reply)
    {
        bool first = !_ledger.HostAnswered;
        var values = _ledger.Receive(reply.TownId, reply.Sequence, reply.Values, out bool dropped);
        if (values == null) return;
        if (first)
            Console.WriteLine("[Coodsz Coop Compat] IG host pack support confirmed for " + reply.TownId);
        var town = MBObjectManager.Instance?.GetObject<Settlement>(reply.TownId)?.Town;
        if (town == null || !OwnedByPlayer(reply.TownId)) return;
        var row = GarrisonRecruitment.Settings(town, true);
        if (row == null) return;
        if (!Write(row, values)) return;
        Console.WriteLine("[Coodsz Coop Compat] Applied IG " + reply.TownId +
            " MaxRecruitThreshold=" + reply.Values[0] + " EnableRecruitFromRegion=" + reply.Values[1] +
            (dropped ? " (the host had a newer value than the edit made here)" : ""));
        // Rebuilding the open panel must not count as the player editing, and must not leave
        // the row on a value the panel's own controls rounded.
        GarrisonRecruitment.SuppressEditNotes++;
        try { GarrisonRecruitmentPanel.Paint(reply.TownId, GarrisonRecruitment.Read(row)); }
        finally { GarrisonRecruitment.SuppressEditNotes--; }
        Write(row, values);
    }

    private static bool Write(object row, int[] values)
    {
        var live = GarrisonRecruitment.Read(row);
        bool changed = false;
        for (int i = 0; i < values.Length && i < live.Length; i++)
        {
            if (values[i] == GarrisonRecruitmentLedger.None || values[i] == live[i]) continue;
            GarrisonRecruitment.Set(row, i + 1, values[i]);
            changed = true;
        }
        return changed;
    }

    // IG's settlement selector (in town or "Display on map") writes CurrentTownForSettings
    // without moving the hero. Only trust that selection while the panel is Expanded
    // (UIManager.CurrentUiState). Once Retracted or NotInitialized fall back to the owned
    // fief the hero stands in, or null.
    private static Town? ActiveTown()
    {
        var hero = Hero.MainHero;
        Town? selected = null;
        try
        {
            var main = AccessTools.TypeByName("ImprovedGarrisons.Main");
            var behavior = AccessTools.Property(main, "GarrisonBehavior")?.GetValue(null);
            if (AccessTools.Property(behavior?.GetType(), "CurrentTownForSettings")?.GetValue(behavior) is Town town &&
                hero != null && town.Settlement.OwnerClan == hero.Clan)
                selected = town;
        }
        catch { /* IG absent or selector unset */ }

        if (selected != null && IsIgPanelExpanded())
            return selected;

        var physical = hero?.CurrentSettlement?.Town;
        if (physical?.Settlement.OwnerClan == hero?.Clan) return physical;
        return null;
    }

    // UIManager.UiState: Expanded=0, Retracted=1, NotInitialized=2.
    private static bool IsIgPanelExpanded()
    {
        try
        {
            var managerType = AccessTools.TypeByName("ImprovedGarrisons.ImprovedGarrisonsUI.UIManager");
            var instance = AccessTools.Property(managerType, "Instance")?.GetValue(null);
            if (instance == null) return false;
            var state = AccessTools.Property(instance.GetType(), "CurrentUiState")?.GetValue(instance);
            if (state == null) return false;
            return Convert.ToInt32(state) == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool OwnedByPlayer(string townId)
    {
        var clan = Hero.MainHero?.Clan;
        if (clan == null || string.IsNullOrEmpty(townId)) return false;
        var settlement = MBObjectManager.Instance?.GetObject<Settlement>(townId);
        return settlement?.OwnerClan == clan;
    }

    public void Dispose()
    {
        _closed = true;
        CampaignEvents.OnSettlementOwnerChangedEvent.ClearListeners(this);
        _broker.Unsubscribe<GarrisonRecruitmentState>(Receive);
        if (ReferenceEquals(Current, this)) Current = null;
        while (_inbox.TryDequeue(out _)) { }
    }
}
#endif
