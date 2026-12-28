#if !COOP_COMPAT_SERVER
using System;
using System.Reflection;
using HarmonyLib;

namespace CoodszCoopCompat;

// IG 4.3.1 caches slider and toggle values inside ImprovedGarrisonsOptionVM. RefreshValues
// does not rebuild those controls, so a delayed host paint must update the backing fields
// (and rebuild the option lists) without calling the public setters that fire edit actions.
internal static class GarrisonRecruitmentPanel
{
    private static WeakReference? _open;
    private static string? _openTownId;
    private static FieldInfo? _boolField;
    private static FieldInfo? _floatField;
    private static MethodInfo? _onPropertyChanged;
    private static MethodInfo? _forceFullRefresh;
    private static bool _ready;

    internal static void Install(Action<string> log)
    {
        _ready = false;
        var vm = AccessTools.TypeByName("ImprovedGarrisons.ImprovedGarrisonsUI.SubMenus.RecruitmentUIVM");
        var option = AccessTools.TypeByName("ImprovedGarrisons.ImprovedGarrisonsUI.UIElements.ImprovedGarrisonsOptionVM");
        var init = AccessTools.DeclaredMethod(vm, "InitializeAll");
        if (vm == null || option == null || init == null) return;
        _boolField = AccessTools.Field(option, "_optionBooleanValue");
        _floatField = AccessTools.Field(option, "_optionFloatValue");
        _onPropertyChanged = AccessTools.Method(option.BaseType, "OnPropertyChanged", new[] { typeof(string) });
        _forceFullRefresh = AccessTools.DeclaredMethod(vm, "ForceFullRefresh");
        if (_boolField == null || _floatField == null || _onPropertyChanged == null || _forceFullRefresh == null)
            return;
        const string owner = "coodsz.coopcompat.ig.recruitment.ui";
        if (Harmony.GetPatchInfo(init)?.Owners.Contains(owner) != true)
            new Harmony(owner).Patch(init, postfix: new HarmonyMethod(typeof(GarrisonRecruitmentPanel), nameof(Capture)));
        _ready = true;
        log("Improved Garrisons recruitment panel paint ready.");
    }

    private static void Capture(object __instance)
    {
        _open = new WeakReference(__instance);
        _openTownId = CurrentTownId();
    }

    private static string? CurrentTownId()
    {
        try
        {
            var main = AccessTools.TypeByName("ImprovedGarrisons.Main");
            var behavior = AccessTools.Property(main, "GarrisonBehavior")?.GetValue(null);
            if (behavior == null) return null;
            var town = AccessTools.Property(behavior.GetType(), "CurrentTownForSettings")?.GetValue(behavior);
            if (town == null) return null;
            var settlement = AccessTools.Property(town.GetType(), "Settlement")?.GetValue(town);
            return AccessTools.Property(settlement?.GetType(), "StringId")?.GetValue(settlement) as string;
        }
        catch
        {
            return null;
        }
    }

    internal static void Paint(string? townId, int[] values)
    {
        if (!_ready || values == null || values.Length < 2) return;
        if (_open?.Target is not { } vm) return;
        // IG's settlement selector can open a recruitment VM for B while the hero is still
        // in A. Only paint when the visible view matches the reply's fief.
        if (!string.IsNullOrEmpty(townId) &&
            !string.Equals(townId, _openTownId, StringComparison.Ordinal))
            return;
        try
        {
            // ForceFullRefresh rebuilds both template and non-template lists from the live
            // GarrisonSettings row (merged values). Do not override the first slider: in
            // template mode that control is recruiter headcount, not the recruitment limit.
            _forceFullRefresh!.Invoke(vm, null);
            PaintBool(vm, "ToggleRegionRecruitment", values[1] != 0);
            if (values.Length > 2) PaintBool(vm, "TogglePrisonerRecruitment", values[2] != 0);
            if (values.Length > 3) PaintBool(vm, "ToggleVanillaRecruitment", values[3] != 0);
            if (values.Length > 7) PaintBool(vm, "ToggleFollowTemplate", values[7] != 0);
        }
        catch (Exception error)
        {
            Console.WriteLine("[Coodsz Coop Compat] IG panel paint skipped: " + error.GetBaseException().Message);
        }
    }

    private static void PaintBool(object vm, string property, bool value)
    {
        var option = AccessTools.Property(vm.GetType(), property)?.GetValue(vm);
        if (option == null || _boolField == null) return;
        if (Equals(_boolField.GetValue(option), value)) return;
        _boolField.SetValue(option, value);
        _onPropertyChanged!.Invoke(option, new object[] { "OptionValueAsBoolean" });
    }
}
#endif
