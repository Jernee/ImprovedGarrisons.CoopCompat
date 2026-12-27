using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;

// Stand ins for what the recruitment handlers use from Bannerlord and Improved Garrisons.

namespace TaleWorlds.CampaignSystem
{
    public sealed class Clan
    {
        public Clan(string stringId)
        {
            StringId = stringId;
        }

        public string StringId { get; }

        public override string ToString() => StringId;
    }

    public sealed class Hero
    {
        public static Hero? MainHero { get; set; }

        public Clan? Clan { get; set; }

        public Settlement? CurrentSettlement { get; set; }
    }

    public abstract class CampaignBehaviorBase
    {
        public abstract void RegisterEvents();

        public abstract void SyncData(IDataStore dataStore);
    }

    public interface IDataStore
    {
        bool SyncData<T>(string key, ref T data);
    }

    // The game passes settlement, open to capture, new owner, old owner, capturer and a detail.
    public sealed class SettlementOwnerChangedEvent
    {
        private readonly List<(object Owner, Action<Settlement, bool, Hero, Hero, Hero, int> Listener)> _listeners = new();

        public int Count => _listeners.Count;

        public void AddNonSerializedListener(object owner, Action<Settlement, bool, Hero, Hero, Hero, int> listener) =>
            _listeners.Add((owner, listener));

        public void ClearListeners(object owner) =>
            _listeners.RemoveAll(entry => ReferenceEquals(entry.Owner, owner));

        public void Raise(Settlement settlement, Hero newOwner, Hero oldOwner)
        {
            foreach (var (_, listener) in _listeners.ToArray())
                listener(settlement, false, newOwner, oldOwner, newOwner, 0);
        }

        public void Clear() => _listeners.Clear();
    }

    public static class CampaignEvents
    {
        public static SettlementOwnerChangedEvent OnSettlementOwnerChangedEvent { get; } = new();
    }
}

namespace TaleWorlds.CampaignSystem.Settlements
{
    public sealed class Settlement
    {
        public Settlement(string stringId, Clan ownerClan)
        {
            StringId = stringId;
            OwnerClan = ownerClan;
            Town = new Town(this);
        }

        public string StringId { get; }

        public Clan OwnerClan { get; set; }

        public Town Town { get; }
    }

    public sealed class Town
    {
        public Town(Settlement settlement)
        {
            Settlement = settlement;
        }

        public Settlement Settlement { get; }

        // IG keys its rows by the localized name. The id stands in for it here.
        public string Name => Settlement.StringId;

        // The fief's garrison. Null when it has none.
        public GarrisonParty? GarrisonParty { get; set; } = new();
    }

    public sealed class GarrisonParty
    {
        public object Party { get; } = new();
    }
}

namespace TaleWorlds.ObjectSystem
{
    public sealed class MBObjectManager
    {
        public static MBObjectManager? Instance { get; set; } = new();

        public Dictionary<string, Settlement> World { get; } = new();

        public T? GetObject<T>(string id) where T : class =>
            World.TryGetValue(id, out var settlement) ? settlement as T : null;
    }
}

namespace ImprovedGarrisons
{
    public static class Main
    {
        // The harness swaps this between the client's and the host's IG data.
        public static SaveSystem.GarrisonBehavior GarrisonBehavior { get; set; } = new();

        public static PartyManager PartyManagement { get; set; } = new();
    }

    // IG asks this for a garrison's size limit. The fief slider stops there.
    public sealed class PartyManager
    {
        public int Capacity { get; set; } = 1000;

        public int GetPartySizeLimit(object party) => Capacity;
    }
}

namespace ImprovedGarrisons.ImprovedGarrisonsUI
{
    // Same values as UIManager.UiState in IG.
    public enum UiState
    {
        Expanded = 0,
        Retracted = 1,
        NotInitialized = 2
    }

    public sealed class UIManager
    {
        public static UIManager Instance { get; set; } = new();

        public UiState CurrentUiState { get; set; } = UiState.NotInitialized;
    }
}

namespace ImprovedGarrisons.SaveSystem
{
    public sealed class GarrisonBehavior
    {
        public Dictionary<string, SaveData.DataTypes.GarrisonSettings> SettlementSettingsData { get; } = new();

        // The panel's settlement selector. It can point at a fief the hero is not in.
        public Town? CurrentTownForSettings { get; set; }

        // The recruitment limit IG's config gives a fief nobody set up. A host can raise it.
        public int UnsetLimit { get; set; } = 50;

        // What IG answers on the dedicated server for a fief nobody set up: its settings for a
        // fief that is not the server hero's. World.Unset holds the same eight values.
        public SaveData.DataTypes.GarrisonSettings? GetTownSettings(Town town) => Silent ? null : new()
        {
            MaxRecruitThreshold = UnsetLimit,
            EnableRecruitFromRegion = true,
            EnablePrisonerRecruitment = false
        };

        // IG returns null when its own lookup throws.
        public bool Silent { get; set; }
    }
}

namespace ImprovedGarrisons.SaveSystem.SaveData.DataTypes
{
    // The eight synced settings, in GarrisonRecruitmentRules.Names order, with the defaults a
    // fresh row has on this PC.
    public sealed class GarrisonSettings
    {
        public int MaxRecruitThreshold { get; set; } = 100;

        public bool EnableRecruitFromRegion { get; set; }

        public bool EnablePrisonerRecruitment { get; set; } = true;

        public bool VanillaRecruitment { get; set; } = true;

        public bool RecruitOnlyEliteUnits { get; set; }

        public bool AllowPrisonerRecruitAboveThreshold { get; set; }

        public bool PrisonerRecruitmentIgnoresTemplate { get; set; }

        public bool RecruitmentFollowsTemplate { get; set; } = true;
    }
}
