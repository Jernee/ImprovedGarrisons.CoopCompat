using System.Collections.Generic;
using TaleWorlds.CampaignSystem;

namespace CoodszCoopCompat;

internal sealed class GarrisonRecruitmentSave : CampaignBehaviorBase
{
    private Dictionary<string, string> _towns = new();

    // IDataStore replaces the dictionary when loading. Always ask the behavior for its current instance.
    internal IDictionary<string, string> Towns => _towns;

    public override void RegisterEvents()
    {
        CampaignEvents.OnSettlementOwnerChangedEvent.AddNonSerializedListener(this,
            (town, open, newOwner, oldOwner, capturer, reason) =>
            {
                if (town?.Town != null && newOwner?.Clan != oldOwner?.Clan)
                    _towns.Remove(town.StringId);
            });
    }

    public override void SyncData(IDataStore store)
    {
        store.SyncData("coodsz_ig_recruitment_v1", ref _towns);
        _towns ??= new Dictionary<string, string>();
    }
}
