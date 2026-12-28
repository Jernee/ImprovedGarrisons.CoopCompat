using System;
using System.Collections.Generic;
using System.Reflection;
using Common.Messaging;
using LiteNetLib;

// Stand ins for what the recruitment handlers use from Coop, LiteNetLib, protobuf-net and Harmony.

namespace ProtoBuf
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ProtoContractAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class ProtoMemberAttribute : Attribute
    {
        public ProtoMemberAttribute(int number)
        {
            Number = number;
        }

        public int Number { get; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public const BindingFlags all =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        // Every game and IG type the handlers look up lives in this assembly. Anything else,
        // like the CoopModPatch bridge, is absent.
        public static Type? TypeByName(string name) => typeof(AccessTools).Assembly.GetType(name);

        public static PropertyInfo? Property(Type? type, string name) => type?.GetProperty(name, all);
    }
}

namespace Common
{
    public static class ModInformation
    {
        // One process plays both sides. The harness raises this while server code runs.
        public static bool IsServer;
    }
}

namespace Common.Messaging
{
    public interface ICommand
    {
    }

    public interface IHandler : IDisposable
    {
    }

    public sealed class MessagePayload<T>
    {
        public MessagePayload(object who, T what)
        {
            Who = who;
            What = what;
        }

        public object Who { get; }

        public T What { get; }
    }

    public interface IMessageBroker
    {
        void Subscribe<T>(Action<MessagePayload<T>> subscriber);

        void Unsubscribe<T>(Action<MessagePayload<T>> subscriber);
    }

    // One side's message broker. Publish hands a message to everyone subscribed to its type.
    public sealed class Broker : IMessageBroker
    {
        private readonly Dictionary<Type, List<Delegate>> _subscribers = new();

        public void Subscribe<T>(Action<MessagePayload<T>> subscriber)
        {
            if (!_subscribers.TryGetValue(typeof(T), out var list))
            {
                list = new List<Delegate>();
                _subscribers[typeof(T)] = list;
            }
            list.Add(subscriber);
        }

        public void Unsubscribe<T>(Action<MessagePayload<T>> subscriber)
        {
            if (_subscribers.TryGetValue(typeof(T), out var list))
                list.Remove(subscriber);
        }

        public void Publish<T>(object who, T what)
        {
            if (!_subscribers.TryGetValue(typeof(T), out var list))
                return;
            foreach (var subscriber in list.ToArray())
                ((Action<MessagePayload<T>>)subscriber)(new MessagePayload<T>(who, what));
        }
    }
}

namespace Common.Network
{
    public interface INetwork
    {
        void SendAll(ICommand message);

        void Send(NetPeer peer, ICommand message);
    }
}

namespace LiteNetLib
{
    // Same values as LiteNetLib's flags.
    public enum ConnectionState
    {
        Outgoing = 2,
        Connected = 4,
        ShutdownRequested = 8,
        Disconnected = 16
    }

    public sealed class NetPeer
    {
        public NetPeer(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public ConnectionState ConnectionState { get; set; } = ConnectionState.Connected;

        public override string ToString() => Name;
    }
}
