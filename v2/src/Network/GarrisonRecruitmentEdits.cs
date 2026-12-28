#if !COOP_COMPAT_SERVER
using System;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;

namespace CoodszCoopCompat;

// Captures the player's edits in the IG panel. Its sliders and toggles call RecruitmentSettings
// (and TrainingSettings for follow template). "Reset Settings" swaps in a fresh row through
// GarrisonBehavior.ResetTownSettings, and the copy buttons swap in a copy of another fief's row
// through ManagementSettings.CopyGarrisonSettings. Those are the only places IG changes the
// eight synced settings of a player's fief. Each setter hook compares the row before and
// after, so a call IG ignores is not reported as an edit. A row swap reports all eight.
internal static class GarrisonRecruitmentEdits
{
    // Controls bound in one campaign must not write after End/Begin builds a new world.
    internal static int CampaignGeneration { get; private set; }
    internal static int BindingGeneration { get; private set; }
    internal static void AdvanceCampaign() => CampaignGeneration++;
    // An established connection ended. Controls bound to it must not write the next world.
    internal static void RetireBindings() => BindingGeneration++;

    internal static void Install(Action<string> log)
    {
        var settings = AccessTools.TypeByName(
            "ImprovedGarrisons.SaveSystem.SaveData.DataManipulationManager.RecruitmentSettings");
        if (settings == null) return;
        const string owner = "coodsz.coopcompat.ig.recruitment.edits";
        var harmony = new Harmony(owner);
        int n = 0;
        n += Patch(harmony, settings, "SetRecruitmentThreshold", typeof(int),
            nameof(ThresholdPrefix), nameof(ThresholdPostfix));
        n += Patch(harmony, settings, "ToggleRegionRecruitment", typeof(bool),
            nameof(RegionPrefix), nameof(RegionPostfix));
        n += Patch(harmony, settings, "TogglePrisonerRecruitment", typeof(bool),
            nameof(PrisonerPrefix), nameof(PrisonerPostfix));
        n += Patch(harmony, settings, "ToggleVanillaRecruitment", typeof(bool),
            nameof(VanillaPrefix), nameof(VanillaPostfix));
        n += Patch(harmony, settings, "ToggleRecruitOnlyElite", typeof(bool),
            nameof(ElitePrefix), nameof(ElitePostfix));
        n += Patch(harmony, settings, "TogglePrisonerRecruitmentAboveThreshold", typeof(bool),
            nameof(AbovePrefix), nameof(AbovePostfix));
        n += Patch(harmony, settings, "TogglePrisonerRecruitmentIgnoresTemplate", typeof(bool),
            nameof(IgnorePrefix), nameof(IgnorePostfix));
        var training = AccessTools.TypeByName(
            "ImprovedGarrisons.SaveSystem.SaveData.DataManipulationManager.TrainingSettings");
        if (training != null)
            n += Patch(harmony, training, "ToggleFollowTemplate", typeof(bool),
                nameof(FollowPrefix), nameof(FollowPostfix));
        n += PatchSwap(harmony, "ImprovedGarrisons.SaveSystem.GarrisonBehavior", "ResetTownSettings",
            new[] { typeof(Town) }, nameof(ResetPostfix));
        n += PatchSwap(harmony, "ImprovedGarrisons.SaveSystem.SaveData.DataManipulationManager.ManagementSettings",
            "CopyGarrisonSettings", new[] { typeof(Town), typeof(Town) }, nameof(CopyPostfix));
        var options = AccessTools.TypeByName(
            "ImprovedGarrisons.ImprovedGarrisonsUI.UIElements.ImprovedGarrisonsOptionVM");
        if (options != null)
        {
            n += Bind(harmony, options, "SetAsSliderOption", nameof(BindSlider));
            n += Bind(harmony, options, "SetAsBooleanOption", nameof(BindToggle));
        }
        if (n > 0) log("Improved Garrisons recruitment native edit capture ready.");
    }

    // The pinned slider/toggle delegates read CurrentTownForSettings when they fire. A control
    // built for town A must keep writing A after the selector moves to B. A null selection
    // stays null so IG's own validity check can ignore it.
    private static int Bind(Harmony harmony, Type type, string name, string prefix)
    {
        var method = AccessTools.DeclaredMethod(type, name);
        if (method == null) return 0;
        if (Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) == true) return 1;
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(GarrisonRecruitmentEdits), prefix));
        return 1;
    }

    private static void BindSlider(ref Action<float>? onChange) => onChange = BindTown(onChange);
    private static void BindToggle(ref Action<bool>? onChange) => onChange = BindTown(onChange);

    private static Action<T>? BindTown<T>(Action<T>? inner)
    {
        if (inner == null) return null;
        int campaign = CampaignGeneration;
        int binding = BindingGeneration;
        var captured = SelectedTown();
        return value =>
        {
            if (campaign != CampaignGeneration) return;
            // After a connection ends, a control from that connection must not write the
            // next world, even if the town object was reused or another fief is selected.
            // While no handler is attached, the same world's panel can still edit locally.
            if (binding != BindingGeneration && GarrisonRecruitmentClient.Current != null) return;
            var current = SelectedTown();
            if (current == null || captured == null || ReferenceEquals(current, captured))
            {
                inner(value);
                return;
            }
            // A newer town object for this same fief means the old control outlived its world.
            if (current.Settlement?.StringId == captured.Settlement?.StringId)
                return;
            try
            {
                SetSelected(captured);
                inner(value);
            }
            finally { SetSelected(current); }
        };
    }

    private static Town? SelectedTown()
    {
        try
        {
            var main = AccessTools.TypeByName("ImprovedGarrisons.Main");
            var behavior = AccessTools.Property(main, "GarrisonBehavior")?.GetValue(null);
            return AccessTools.Property(behavior?.GetType(), "CurrentTownForSettings")?.GetValue(behavior) as Town;
        }
        catch { return null; }
    }

    private static void SetSelected(Town? town)
    {
        try
        {
            var main = AccessTools.TypeByName("ImprovedGarrisons.Main");
            var behavior = AccessTools.Property(main, "GarrisonBehavior")?.GetValue(null);
            AccessTools.Property(behavior?.GetType(), "CurrentTownForSettings")?.SetValue(behavior, town);
        }
        catch { /* selector unavailable */ }
    }

    private static int Patch(Harmony harmony, Type type, string name, Type arg, string prefix, string postfix)
    {
        var method = AccessTools.DeclaredMethod(type, name, new[] { typeof(Town), arg });
        if (method == null) return 0;
        if (Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) == true) return 1;
        harmony.Patch(method,
            prefix: new HarmonyMethod(typeof(GarrisonRecruitmentEdits), prefix),
            postfix: new HarmonyMethod(typeof(GarrisonRecruitmentEdits), postfix));
        return 1;
    }

    // The value before IG's setter runs, or None when the fief is not the player's. IG writes
    // a fief of another clan to a throwaway row.
    private static int Before(Town? town, int field)
    {
        var clan = Hero.MainHero?.Clan;
        if (town?.Settlement == null || clan == null || town.Settlement.OwnerClan != clan)
            return GarrisonRecruitmentLedger.None;
        var row = GarrisonRecruitment.Settings(town, true);
        return row == null ? GarrisonRecruitmentLedger.None : GarrisonRecruitment.Read(row)[field - 1];
    }

    private static void Note(Town? town, int field, int from)
    {
        if (from == GarrisonRecruitmentLedger.None || GarrisonRecruitment.SuppressEditNotes != 0) return;
        if (town?.Settlement == null) return;
        var id = town.Settlement.StringId;
        var row = GarrisonRecruitment.Settings(town, false);
        if (string.IsNullOrEmpty(id) || row == null) return;
        int to = GarrisonRecruitment.Read(row)[field - 1];
        if (from == to) return;
        GarrisonRecruitmentClient.Report(id, field, from, to);
    }

    private static int PatchSwap(Harmony harmony, string typeName, string name, Type[] arguments, string postfix)
    {
        var type = AccessTools.TypeByName(typeName);
        var method = type == null ? null : AccessTools.DeclaredMethod(type, name, arguments);
        if (method == null) return 0;
        if (Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) == true) return 1;
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(GarrisonRecruitmentEdits), postfix));
        return 1;
    }

    // After IG swapped in a whole row for one of the player's fiefs: report the row as it is.
    private static void AfterSwap(Town? town)
    {
        var clan = Hero.MainHero?.Clan;
        if (GarrisonRecruitment.SuppressEditNotes != 0) return;
        if (town?.Settlement == null || clan == null || town.Settlement.OwnerClan != clan) return;
        var id = town.Settlement.StringId;
        var row = GarrisonRecruitment.Settings(town, false);
        if (string.IsNullOrEmpty(id) || row == null) return;
        GarrisonRecruitmentClient.ReportRow(id, GarrisonRecruitment.Read(row));
    }

    private static void ResetPostfix(Town town) => AfterSwap(town);

    // IG names the fief that receives the copy "to".
    private static void CopyPostfix(Town to) => AfterSwap(to);

    private static void ThresholdPrefix(Town town, ref int __state) => __state = Before(town, 1);
    private static void ThresholdPostfix(Town town, int __state) => Note(town, 1, __state);

    private static void RegionPrefix(Town town, ref int __state) => __state = Before(town, 2);
    private static void RegionPostfix(Town town, int __state) => Note(town, 2, __state);

    private static void PrisonerPrefix(Town town, ref int __state) => __state = Before(town, 3);
    private static void PrisonerPostfix(Town town, int __state) => Note(town, 3, __state);

    private static void VanillaPrefix(Town town, ref int __state) => __state = Before(town, 4);
    private static void VanillaPostfix(Town town, int __state) => Note(town, 4, __state);

    private static void ElitePrefix(Town town, ref int __state) => __state = Before(town, 5);
    private static void ElitePostfix(Town town, int __state) => Note(town, 5, __state);

    private static void AbovePrefix(Town town, ref int __state) => __state = Before(town, 6);
    private static void AbovePostfix(Town town, int __state) => Note(town, 6, __state);

    private static void IgnorePrefix(Town town, ref int __state) => __state = Before(town, 7);
    private static void IgnorePostfix(Town town, int __state) => Note(town, 7, __state);

    private static void FollowPrefix(Town town, ref int __state) => __state = Before(town, 8);
    private static void FollowPostfix(Town town, int __state) => Note(town, 8, __state);
}
#endif
