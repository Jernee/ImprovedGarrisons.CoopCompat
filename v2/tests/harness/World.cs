using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using Common.Messaging;
using Common.Network;
using ImprovedGarrisons.ImprovedGarrisonsUI;
using ImprovedGarrisons.SaveSystem.SaveData.DataTypes;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;
using IgBehavior = ImprovedGarrisons.SaveSystem.GarrisonBehavior;
using IgMain = ImprovedGarrisons.Main;

namespace CoodszCoopCompat.Harness
{
    // A failed check. The harness returns its message instead of a stack trace.
    internal sealed class CheckFailed : Exception
    {
        internal CheckFailed(string message)
            : base(message)
        {
        }
    }

    // The orders the client sent, in order. Unsent holds the ones the host has not received yet.
    internal sealed class ClientLink : INetwork
    {
        internal readonly List<GarrisonRecruitmentOrder> Sent = new();
        internal readonly Queue<GarrisonRecruitmentOrder> Unsent = new();

        public void SendAll(ICommand message)
        {
            if (message is not GarrisonRecruitmentOrder order)
                throw new CheckFailed("the client sent a " + message.GetType().Name);
            var copy = World.Copy(order);
            Sent.Add(copy);
            Unsent.Enqueue(copy);
        }

        public void Send(NetPeer peer, ICommand message) =>
            throw new CheckFailed("the client sent to one peer instead of the host");
    }

    // The host's answers that have not reached their player yet.
    internal sealed class HostLink : INetwork
    {
        internal readonly List<(NetPeer Peer, GarrisonRecruitmentState State)> Unsent = new();

        public void SendAll(ICommand message) =>
            throw new CheckFailed("the host sent to everyone instead of one player");

        public void Send(NetPeer peer, ICommand message)
        {
            if (message is not GarrisonRecruitmentState state)
                throw new CheckFailed("the host sent a " + message.GetType().Name);
            Unsent.Add((peer, World.Copy(state)));
        }
    }

    // Saves and loads the campaign record through JSON, like a save file would.
    internal sealed class MemoryStore : IDataStore
    {
        private readonly bool _loading;

        internal MemoryStore(bool loading, string json)
        {
            _loading = loading;
            Json = json;
        }

        internal string Json { get; private set; }

        public bool SyncData<T>(string key, ref T data)
        {
            if (key != "coodsz_ig_recruitment_v1")
                throw new CheckFailed("unexpected save key " + key);
            if (_loading)
                data = JsonSerializer.Deserialize<T>(Json)!;
            else
                Json = JsonSerializer.Serialize(data);
            return true;
        }
    }

    // One player's game and the dedicated server in one process. Both share the campaign
    // objects (fiefs, owners), each has its own IG data. Host() switches to the server's world
    // while server code runs, then switches back.
    internal sealed class World : IDisposable
    {
        internal static readonly int[] StartA = { 336, 1, 1, 1, 0, 0, 0, 1 };
        internal static readonly int[] StartB = { 270, 0, 1, 1, 0, 0, 0, 1 };
        internal static readonly int[] StartC = { 400, 1, 0, 1, 0, 0, 0, 0 };
        // What the host uses for a fief with no stored row (the IG stand in's answer).
        internal static readonly int[] Unset = { 50, 1, 0, 1, 0, 0, 0, 1 };

        private static readonly FieldInfo LedgerField =
            typeof(GarrisonRecruitmentClient).GetField("_ledger", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("GarrisonRecruitmentClient has no _ledger field");

        private readonly IgBehavior _clientIg = new();
        private readonly IgBehavior _hostIg = new();

        internal readonly Clan Clan = new("clan");
        internal readonly NetPeer Peer = new("player");
        internal readonly Broker ClientBus = new();
        internal readonly Broker HostBus = new();
        internal readonly ClientLink ClientLink = new();
        internal readonly HostLink HostLink = new();
        internal readonly GarrisonRecruitmentSave Save = new();
        internal readonly GarrisonRecruitmentServer Server;
        internal readonly Town A;
        internal readonly Town B;
        internal readonly Town C;
        internal GarrisonRecruitmentClient? Client;

        // Every static the handlers touch starts fresh, so cases never leak into each other.
        // staging opens the window in which edits made before the handler exists are kept.
        internal World(bool attach = true, bool staging = false)
        {
            Common.ModInformation.IsServer = false;
            MBObjectManager.Instance = new MBObjectManager();
            CampaignEvents.OnSettlementOwnerChangedEvent.Clear();
            UIManager.Instance = new UIManager();
            IgMain.PartyManagement = new ImprovedGarrisons.PartyManager();
            IgMain.GarrisonBehavior = _clientIg;
            Hero.MainHero = new Hero { Clan = Clan };
            GarrisonSession.Peers.Clear();
            GarrisonSession.Peers[Peer] = Clan;
            GarrisonSession.SavedTowns = () => Save.Towns;
            GarrisonRecruitment.SuppressEditNotes = 0;
            GarrisonRecruitmentClient.Current = null;
            GarrisonRecruitmentServer.Current = null;
            GarrisonRecruitmentPanel.Reset();
            GarrisonRecruitmentClient.CloseFirstAttach();
            if (staging)
                GarrisonRecruitmentClient.ArmFirstAttach();

            GarrisonRecruitment.Install(_ => { });
            if (!GarrisonRecruitment.Active)
                throw new CheckFailed("GarrisonRecruitment.Install did not find the IG stand ins");
            // The host's campaign record drops a fief's entry when its owner clan changes.
            Save.RegisterEvents();

            A = AddTown("A", StartA);
            B = AddTown("B", StartB);
            C = AddTown("C", StartC);
            Server = Host(() => new GarrisonRecruitmentServer(HostBus, HostLink));
            if (attach)
                Attach();
        }

        internal Town[] Towns => new[] { A, B, C };

        // The host's IG data, for cases that change the host's IG config.
        internal IgBehavior HostIg => _hostIg;

        internal GarrisonRecruitmentLedger Ledger =>
            (GarrisonRecruitmentLedger)LedgerField.GetValue(Client ?? throw new CheckFailed("no client attached"))!;

        // The connection comes up and the client handler is built, like GarrisonSession.Tick does.
        internal void Attach() => Client = new GarrisonRecruitmentClient(ClientBus, ClientLink);

        internal void Host(Action server)
        {
            Host(() =>
            {
                server();
                return 0;
            });
        }

        internal T Host<T>(Func<T> server)
        {
            Common.ModInformation.IsServer = true;
            IgMain.GarrisonBehavior = _hostIg;
            try
            {
                return server();
            }
            finally
            {
                IgMain.GarrisonBehavior = _clientIg;
                Common.ModInformation.IsServer = false;
            }
        }

        internal NetPeer Clanmate(string name, Clan? clan = null)
        {
            var peer = new NetPeer(name);
            GarrisonSession.Peers[peer] = clan ?? Clan;
            return peer;
        }

        // ---- The player's PC ----

        internal int[] ClientRow(Town town) => GarrisonRecruitment.Read(GarrisonRecruitment.Settings(town, true)!);

        // What IG's setter plus the edit hook do: the row is written first, then the change is
        // noted from the value before to the value after. A fief of another clan is not noted.
        internal bool Edit(Town town, int field, int value)
        {
            if (town.Settlement.OwnerClan != Hero.MainHero?.Clan)
                return false;
            var row = GarrisonRecruitment.Settings(town, true)!;
            int from = GarrisonRecruitment.Read(row)[field - 1];
            GarrisonRecruitment.Set(row, field, value);
            int to = GarrisonRecruitment.Read(row)[field - 1];
            if (from == to || GarrisonRecruitment.SuppressEditNotes != 0)
                return false;
            GarrisonRecruitmentClient.Report(town.Settlement.StringId, field, from, to);
            return true;
        }

        // Puts values on this PC's row without the player doing anything.
        internal void SetClientRow(Town town, int[] values)
        {
            var row = GarrisonRecruitment.Settings(town, true)!;
            for (int i = 0; i < values.Length; i++)
                GarrisonRecruitment.Set(row, i + 1, values[i]);
        }

        // "Reset Settings" in the panel: IG swaps in a fresh row.
        internal void Reset(Town town) => SwapRow(town, GarrisonRecruitment.Read(new GarrisonSettings()));

        // A copy button: the fief gets a copy of another fief's row.
        internal void CopyRow(Town from, Town to) => SwapRow(to, ClientRow(from));

        // What IG plus the row swap hooks do: the fief gets a new row object, then the hook
        // reports the row as it is now.
        private void SwapRow(Town town, int[] values)
        {
            var fresh = new GarrisonSettings();
            for (int i = 0; i < values.Length; i++)
                GarrisonRecruitment.Set(fresh, i + 1, values[i]);
            _clientIg.SettlementSettingsData[town.Name] = fresh;
            GarrisonRecruitmentClient.ReportRow(town.Settlement.StringId, GarrisonRecruitment.Read(fresh));
        }

        // The panel's selector and whether the panel is expanded.
        internal void Panel(Town? selected, UiState state)
        {
            _clientIg.CurrentTownForSettings = selected;
            UIManager.Instance.CurrentUiState = state;
        }

        internal void Stand(Town? town) => Hero.MainHero!.CurrentSettlement = town?.Settlement;

        // The fief GarrisonRecruitmentClient treats as on screen, for traces.
        internal string OnScreen()
        {
            var clan = Hero.MainHero?.Clan;
            var selected = _clientIg.CurrentTownForSettings;
            if (selected != null && selected.Settlement.OwnerClan == clan && UIManager.Instance.CurrentUiState == UiState.Expanded)
                return selected.Settlement.StringId;
            var here = Hero.MainHero?.CurrentSettlement;
            if (here != null && here.OwnerClan == clan)
                return here.StringId;
            return "nothing";
        }

        internal void ClientTick(float dt) => (Client ?? throw new CheckFailed("no client attached")).Tick(dt);

        internal void Answer(GarrisonRecruitmentState state) => ClientBus.Publish(Peer, state);

        // ---- The wire and the host ----

        internal void Deliver(GarrisonRecruitmentOrder order, NetPeer? peer = null) =>
            Host(() => HostBus.Publish(peer ?? Peer, order));

        internal void DeliverAll()
        {
            while (ClientLink.Unsent.Count > 0)
                Deliver(ClientLink.Unsent.Dequeue());
        }

        // Runs one server tick and returns every answer it sent.
        internal List<(NetPeer Peer, GarrisonRecruitmentState State)> HostTick()
        {
            Host(() => Server.Tick());
            var answers = new List<(NetPeer, GarrisonRecruitmentState)>(HostLink.Unsent);
            HostLink.Unsent.Clear();
            return answers;
        }

        // An order from this peer reaches the host and the host ticks. Returns the host's answer
        // to it. Answers for the player go to the client, which handles them at its next tick.
        internal GarrisonRecruitmentState? SendOrder(NetPeer peer, Town town, int sequence, int field, int expected, int value)
        {
            Deliver(new GarrisonRecruitmentOrder
            {
                TownId = town.Settlement.StringId,
                Sequence = sequence,
                Field = field,
                Expected = expected,
                Value = value
            }, peer);
            GarrisonRecruitmentState? answer = null;
            foreach (var (to, state) in HostTick())
            {
                if (to == peer)
                    answer = state;
                else if (to == Peer)
                    Answer(state);
            }
            return answer;
        }

        // Rounds of: the client ticks, its orders reach the host, the host ticks, the answers
        // reach the client (which handles them at its next tick).
        internal void Exchange(int rounds, float dt)
        {
            for (int i = 0; i < rounds; i++)
            {
                ClientTick(dt);
                DeliverAll();
                foreach (var (to, state) in HostTick())
                    if (to == Peer)
                        Answer(state);
            }
        }

        internal int[]? HostRow(Town town) => Host(() =>
            GarrisonRecruitment.Settings(town, false) is { } row ? GarrisonRecruitment.Read(row) : null);

        internal object? HostSettings(Town town, bool create) => Host(() => GarrisonRecruitment.Settings(town, create));

        // What the host uses for the fief right now, stored row or not.
        internal int[] HostEffective(Town town) => Host(() => GarrisonRecruitment.Effective(town))
            ?? throw new CheckFailed("the host has no settings at all for " + town.Settlement.StringId);

        internal void SetHostRow(Town town, int[] values)
        {
            Host(() =>
            {
                var row = GarrisonRecruitment.Settings(town, true)!;
                for (int i = 0; i < values.Length; i++)
                    GarrisonRecruitment.Set(row, i + 1, values[i]);
            });
        }

        // IG's own owner hook on the host deletes the fief's row.
        internal void DropHostRow(Town town) => Host(() => _hostIg.SettlementSettingsData.Remove(town.Name));

        // The campaign record after a save and load, raw.
        internal string? SavedRecord(Town town)
        {
            var saving = new MemoryStore(false, "");
            Save.SyncData(saving);
            var loaded = new GarrisonRecruitmentSave();
            loaded.SyncData(new MemoryStore(true, saving.Json));
            return loaded.Towns.TryGetValue(town.Settlement.StringId, out var record) ? record : null;
        }

        // The campaign record after a save and load, decoded for the fief's owner clan.
        internal int[]? Saved(Town town) =>
            SavedRecord(town) is { } record ? GarrisonRecruitmentRules.Decode(town.Settlement.OwnerClan.StringId, record) : null;

        // The fief changes owner: the owner is set, then the game raises the event.
        internal void ChangeOwner(Town town, Clan clan)
        {
            var oldOwner = new Hero { Clan = town.Settlement.OwnerClan };
            var newOwner = new Hero { Clan = clan };
            town.Settlement.OwnerClan = clan;
            CampaignEvents.OnSettlementOwnerChangedEvent.Raise(town.Settlement, newOwner, oldOwner);
        }

        public void Dispose()
        {
            Client?.Dispose();
            Server.Dispose();
            CampaignEvents.OnSettlementOwnerChangedEvent.Clear();
            GarrisonRecruitmentClient.CloseFirstAttach();
            GarrisonSession.Peers.Clear();
            GarrisonSession.SavedTowns = null;
            Common.ModInformation.IsServer = false;
            IgMain.GarrisonBehavior = new IgBehavior();
            Hero.MainHero = null;
        }

        internal static GarrisonRecruitmentOrder Copy(GarrisonRecruitmentOrder order) => new()
        {
            TownId = order.TownId,
            Sequence = order.Sequence,
            Field = order.Field,
            Expected = order.Expected,
            Value = order.Value
        };

        internal static GarrisonRecruitmentState Copy(GarrisonRecruitmentState state) => new()
        {
            TownId = state.TownId,
            Sequence = state.Sequence,
            Values = (int[])state.Values.Clone()
        };

        internal static string Show(int[]? values) => values == null ? "none" : string.Join(",", values);

        internal static string Show(GarrisonRecruitmentOrder order) =>
            order.TownId + " #" + order.Sequence + " f" + order.Field + " " + order.Expected + "->" + order.Value;

        private Town AddTown(string id, int[] hostValues)
        {
            var settlement = new Settlement(id, Clan);
            MBObjectManager.Instance!.World[id] = settlement;
            SetHostRow(settlement.Town, hostValues);
            return settlement.Town;
        }
    }
}
