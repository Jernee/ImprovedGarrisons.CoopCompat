using System;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace CoodszCoopCompat;

public sealed class CompatSubModule : MBSubModuleBase
{
#if COOP_COMPAT_SERVER
    // IG reads its configuration before its OnGameStart. The headless directory must
    // already be available when that happens, regardless of campaign behavior order.
    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        if (ImprovedGarrisonsCoopCompat.Server.IsDedicated)
            GarrisonSaveDirectory.Install(Log);
    }

    protected override void OnBeforeInitialModuleScreenSetAsRoot()
    {
        base.OnBeforeInitialModuleScreenSetAsRoot();
        if (ImprovedGarrisonsCoopCompat.Server.IsDedicated)
            GarrisonSaveDirectory.Install(Log);
    }
#endif

    protected override void OnApplicationTick(float dt)
    {
        base.OnApplicationTick(dt);
        GarrisonNetworkLoader.Tick(dt);
    }

    protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
    {
        base.OnGameStart(game, gameStarterObject);
#if COOP_COMPAT_SERVER
        ImprovedGarrisonsCoopCompat.Hooks.TryApply(lastTry: true);
        if (!ImprovedGarrisonsCoopCompat.Hooks.BaseModLoaded) return;
        if (GameNetwork.IsDedicatedServer && gameStarterObject is TaleWorlds.CampaignSystem.CampaignGameStarter starter)
        {
            GarrisonSaveDirectory.Install(Log, finalAttempt: true);
            var saves = new GarrisonRecruitmentSave();
            starter.AddBehavior(saves);
            GarrisonNetworkLoader.SavedTowns = () => saves.Towns;
        }
#endif
        Coodsz.IgPartySize.PartySizeHandBack.TryInstall(Log);
        GarrisonNetworkLoader.Start(Log);
    }

    public override void OnGameEnd(Game game)
    {
        GarrisonNetworkLoader.End();
        GarrisonNetworkLoader.SavedTowns = null;
        base.OnGameEnd(game);
    }

    private static void Log(string line) => Console.WriteLine("[Coodsz Coop Compat] " + line);
}
