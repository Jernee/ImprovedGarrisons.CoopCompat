using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Common.Messaging;
#if COOP_API
using Coop.Api.Messaging;
#endif
using Common.Network;
using CoodszCoopCompat;
using LiteNetLib;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;

namespace CoodszCoopCompat;

public sealed class GarrisonRecruitmentServer : IHandler
{
    // NetPeer inherits IPEndPoint, so Equals/GetHashCode collide for reconnects on the same
    // address. Dictionaries must key by object identity for the live connection.
    private sealed class PeerIdentity : IEqualityComparer<NetPeer>
    {
        public static readonly PeerIdentity Instance = new();
        public bool Equals(NetPeer? x, NetPeer? y) => ReferenceEquals(x, y);
        public int GetHashCode(NetPeer obj) => RuntimeHelpers.GetHashCode(obj);
    }

    private readonly struct OrderKey : IEquatable<OrderKey>
    {
        public readonly NetPeer Peer;
        public readonly string TownId;
        public OrderKey(NetPeer peer, string townId) { Peer = peer; TownId = townId; }
        public bool Equals(OrderKey other) => ReferenceEquals(Peer, other.Peer) && TownId == other.TownId;
        public override bool Equals(object? obj) => obj is OrderKey other && Equals(other);
        public override int GetHashCode() =>
            (RuntimeHelpers.GetHashCode(Peer) * 397) ^ StringComparer.Ordinal.GetHashCode(TownId);
    }

    internal static volatile GarrisonRecruitmentServer? Current;
    private readonly IMessageBroker _broker;
    private readonly INetwork _network;
    private readonly Dictionary<OrderKey, GarrisonRecruitmentOrder> _orders = new();
    private readonly Dictionary<OrderKey, int> _lastSequence = new();
    private readonly HashSet<NetPeer> _knownPeers = new(PeerIdentity.Instance);
    // The highest limit each player was answered with. A copy button can write it on another fief.
    private readonly Dictionary<NetPeer, int> _highestLimitShown = new(PeerIdentity.Instance);

    public GarrisonRecruitmentServer(IMessageBroker broker, INetwork network)
    {
        _broker = broker;
        _network = network;
        broker.Subscribe<GarrisonRecruitmentOrder>(Receive);
        Current = this;
    }

    private void Receive(MessagePayload<GarrisonRecruitmentOrder> payload)
    {
        var order = payload.What;
        if (!GarrisonRecruitment.Active || !global::Common.ModInformation.IsServer || payload.Who is not NetPeer peer ||
            order == null || string.IsNullOrEmpty(order.TownId) || order.TownId.Length > 128 ||
            (order.Field != 0 && (!GarrisonRecruitment.Valid(order.Field, order.Value) ||
                                   !GarrisonRecruitment.Valid(order.Field, order.Expected)))) return;
        var key = new OrderKey(peer, order.TownId);
        lock (_orders)
        {
            _knownPeers.Add(peer);
            // Keep the newest order for this connection+fief so a probe for B never replaces
            // an unresolved edit for A, and a stale retry cannot leapfrog a newer sequence.
            if (_orders.TryGetValue(key, out var queued) &&
                GarrisonRecruitmentSync.KeepsWaitingOrder(queued.Sequence, order.Sequence))
                return;
            if (_orders.ContainsKey(key) || _orders.Count < 512)
                _orders[key] = order;
        }
    }

    internal void Tick()
    {
        KeyValuePair<OrderKey, GarrisonRecruitmentOrder>[] orders;
        lock (_orders)
        {
            DropDisconnected();
            if (_orders.Count == 0) return;
            orders = new KeyValuePair<OrderKey, GarrisonRecruitmentOrder>[_orders.Count];
            ((ICollection<KeyValuePair<OrderKey, GarrisonRecruitmentOrder>>)_orders).CopyTo(orders, 0);
            _orders.Clear();
        }
        foreach (var item in orders)
        {
            var peer = item.Key.Peer;
            var order = item.Value;
            var town = MBObjectManager.Instance?.GetObject<Settlement>(order.TownId)?.Town;
            if (town == null || peer.ConnectionState != ConnectionState.Connected ||
                GarrisonSession.ClanOf(peer) is not { } clan || town.Settlement.OwnerClan != clan) continue;
            var saves = GarrisonSession.SavedTowns?.Invoke();
            // A missing record is normal before the first save. Drop the live row only after
            // this process has already stored the town and a clan transfer then removed it.
            if (saves != null && saves.ContainsKey(order.TownId))
                GarrisonRecruitment.NoteRecorded(order.TownId);
            else if (saves != null && GarrisonRecruitment.RecordWasCleared(order.TownId))
                GarrisonRecruitment.InvalidateTown(town);
            // A question must not change what the fief does, so it only reads. A row is stored
            // when a change is applied.
            var values = GarrisonRecruitment.Effective(town);
            if (values == null) continue;
            var key = item.Key;
            int last = _lastSequence.TryGetValue(key, out var seen) ? seen : 0;
            bool duplicate = GarrisonRecruitmentSync.IsDuplicateSequence(last, order.Sequence);
            int shown = _highestLimitShown.TryGetValue(peer, out var highest) ? highest : 0;
            bool taken = order.Field != 1 ||
                GarrisonRecruitmentSync.TakesLimit(order.Value, GarrisonRecruitment.LimitBound(town), shown);
            if (taken && GarrisonRecruitmentSync.Applies(values, order.Field, order.Expected, duplicate))
            {
                var row = GarrisonRecruitment.Settings(town, true);
                if (row == null) continue;
                // A new row starts from what the fief used until now, so no other setting jumps.
                for (int i = 0; i < values.Length; i++)
                    GarrisonRecruitment.Set(row, i + 1, values[i]);
                GarrisonRecruitment.Set(row, order.Field, order.Value);
                values = GarrisonRecruitment.Read(row);
                if (saves != null)
                {
                    saves[order.TownId] = GarrisonRecruitmentRules.Encode(clan.StringId, values);
                    GarrisonRecruitment.NoteRecorded(order.TownId);
                }
                Console.WriteLine("[Coodsz Coop Compat] IG " + order.TownId + " " +
                    GarrisonRecruitment.Names[order.Field - 1] + "=" + values[order.Field - 1]);
            }
            // Advance even when CAS misses so a later return to the old Expected cannot replay
            // on this connection and fief. Other fiefs keep their own watermark.
            if (order.Sequence > last)
                _lastSequence[key] = order.Sequence;
            if (values[0] > shown)
                _highestLimitShown[peer] = values[0];
            _network.Send(peer, new GarrisonRecruitmentState {
                TownId = order.TownId, Values = values, Sequence = order.Sequence
            });
        }
    }

    private void DropDisconnected()
    {
        List<NetPeer>? gone = null;
        foreach (var peer in _knownPeers)
        {
            if (peer.ConnectionState == ConnectionState.Connected) continue;
            gone ??= new List<NetPeer>();
            gone.Add(peer);
        }
        if (gone == null) return;
        foreach (var peer in gone)
        {
            _knownPeers.Remove(peer);
            _highestLimitShown.Remove(peer);
            var dropOrders = new List<OrderKey>();
            foreach (var key in _orders.Keys)
                if (ReferenceEquals(key.Peer, peer)) dropOrders.Add(key);
            foreach (var key in dropOrders) _orders.Remove(key);
            var dropSeq = new List<OrderKey>();
            foreach (var key in _lastSequence.Keys)
                if (ReferenceEquals(key.Peer, peer)) dropSeq.Add(key);
            foreach (var key in dropSeq) _lastSequence.Remove(key);
        }
    }

    public void Dispose()
    {
        _broker.Unsubscribe<GarrisonRecruitmentOrder>(Receive);
        if (ReferenceEquals(Current, this)) Current = null;
        lock (_orders)
        {
            _orders.Clear();
            _lastSequence.Clear();
            _knownPeers.Clear();
            _highestLimitShown.Clear();
        }
    }
}
