using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using CoodszSettingsSync;
using TaleWorlds.CampaignSystem;

namespace CoodszCoopCompat;

internal static class GarrisonNetworkLoader
{
    internal static Func<IDictionary<string, string>>? SavedTowns;
    private static Assembly? _network;
    private static Action<float>? _tick;
    private static Action? _end;
    private static Action<string>? _log;
    private static float _wait;

    internal static void Start(Action<string> log)
    {
        End();
        if (CoopProbe.FindLoaded("ImprovedGarrisons", "ImprovedGarrisons.Main") != null)
            _log = log;
    }

    internal static void Tick(float dt)
    {
        if (_log == null) return;
        try
        {
            if (_tick == null)
            {
                if ((_wait += dt) < 0.5f) return;
                _wait = 0;
                if (CoopProbe.FindLoaded("Common", "Common.Network.INetwork") == null ||
                    CoopProbe.FindLoaded("GameInterface", "GameInterface.ContainerProvider") == null) return;
                // Coop's API moved the message types from Common.Messaging to Coop.Api.Messaging; wait for Coop.Api.
                bool coopApi = CoopProbe.FindLoaded("Common", "Common.Messaging.IMessage") == null;
                if (coopApi && CoopProbe.FindLoaded("Coop.Api", "Coop.Api.Messaging.IMessage") == null) return;
                if (_network == null)
                {
                    using var source = typeof(GarrisonNetworkLoader).Assembly.GetManifestResourceStream(
                        coopApi ? "CoodszCoopCompat.Network.CoopApi.dll" : "CoodszCoopCompat.Network.dll")
                        ?? throw new InvalidOperationException(coopApi
                            ? "embedded Coop network adapter for Coop's API is missing"
                            : "embedded Coop network adapter is missing");
                    using var contents = new MemoryStream();
                    source.CopyTo(contents);
                    _network = Assembly.Load(contents.ToArray());
                }
                var type = _network.GetType("CoodszCoopCompat.GarrisonSession", true)!;
                var begin = (Action<Action<string>, Func<object, Clan?>, Func<IDictionary<string, string>>?>)Delegate.CreateDelegate(
                    typeof(Action<Action<string>, Func<object, Clan?>, Func<IDictionary<string, string>>?>), type.GetMethod("Begin")!);
                _end = (Action)Delegate.CreateDelegate(typeof(Action), type.GetMethod("End")!);
                _tick = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), type.GetMethod("Tick")!);
                begin(_log, ClanOf, SavedTowns);
            }
            _tick(dt);
        }
        catch (Exception e)
        {
            _log?.Invoke("Improved Garrisons recruitment synchronization failed: " + e.GetBaseException().Message);
            End();
        }
    }

    private static Clan? ClanOf(object peer)
    {
#if COOP_COMPAT_SERVER
        if (ImprovedGarrisonsCoopCompat.Coop.ClanOf(peer, out var clan) == ImprovedGarrisonsCoopCompat.ClanLookup.Found)
            return clan;
#endif
        return null;
    }

    internal static void End()
    {
        _end?.Invoke();
        _end = null;
        _tick = null;
        _log = null;
        _wait = 0;
    }
}
