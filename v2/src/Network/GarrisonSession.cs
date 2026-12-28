using System;
using System.Collections.Generic;
using Common.Messaging;
#if COOP_API
using Coop.Api.Messaging;
#endif
using Common.Network;
using GameInterface;
using TaleWorlds.CampaignSystem;

namespace CoodszCoopCompat;

public static class GarrisonSession
{
    internal static Func<object, Clan?> ClanOf { get; private set; } = _ => null;
    internal static Func<IDictionary<string, string>>? SavedTowns { get; private set; }
    private static INetwork? _network;
    private static IDisposable? _handler;
    private static float _poll;

    public static void Begin(Action<string> log, Func<object, Clan?> clanOf, Func<IDictionary<string, string>>? savedTowns)
    {
        End();
        ClanOf = clanOf;
        SavedTowns = savedTowns;
#if !COOP_COMPAT_SERVER
        GarrisonRecruitmentClient.ArmFirstAttach();
#endif
        GarrisonRecruitment.Install(log);
    }

    public static void Tick(float dt)
    {
        if (!GarrisonRecruitment.Active) return;
        if ((_poll += dt) >= 0.5f)
        {
            _poll = 0;
            ContainerProvider.TryResolve<INetwork>(out var network);
            if (!ReferenceEquals(network, _network))
            {
                // Only the first attach after Begin keeps notes. A disconnect or a
                // replacement connection drops anything staged after that.
#if !COOP_COMPAT_SERVER
                bool firstAttach = _network == null && network != null &&
                    GarrisonRecruitmentClient.StageBeforeFirstAttach;
                if (!firstAttach)
                {
                    GarrisonRecruitmentClient.CloseFirstAttach();
                    if (_network != null)
                        GarrisonRecruitmentEdits.RetireBindings();
                }
#endif
                _handler?.Dispose();
                _handler = null;
                _network = network;
                if (network != null)
                {
#if COOP_COMPAT_SERVER
                    _handler = new GarrisonRecruitmentServer(MessageBroker.Instance, network);
#else
                    _handler = new GarrisonRecruitmentClient(MessageBroker.Instance, network);
                    if (firstAttach)
                        GarrisonRecruitmentClient.EndStagingWindow();
#endif
                }
            }
        }
#if COOP_COMPAT_SERVER
        GarrisonRecruitmentServer.Current?.Tick();
#else
        GarrisonRecruitmentClient.Current?.Tick(dt);
#endif
    }

    public static void End()
    {
        _handler?.Dispose();
        _handler = null;
        _network = null;
        _poll = 0;
#if !COOP_COMPAT_SERVER
        GarrisonRecruitmentClient.CloseFirstAttach();
        GarrisonRecruitmentEdits.AdvanceCampaign();
        GarrisonRecruitmentEdits.RetireBindings();
#endif
        ClanOf = _ => null;
        SavedTowns = null;
    }
}
