using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem.Settlements;

namespace CoodszCoopCompat;

internal static class GarrisonRecruitment
{
    internal static string[] Names => GarrisonRecruitmentRules.Names;

    private static PropertyInfo[] _fields = Array.Empty<PropertyInfo>();
    private static PropertyInfo? _behavior;
    private static PropertyInfo? _towns;
    private static MethodInfo? _townSettings;
    private static PropertyInfo? _partyManager;
    private static MethodInfo? _partySizeLimit;
    private static Type? _settingsType;
    // Raised while the pack itself writes a row or rebuilds the panel. The IG hooks ignore
    // anything that happens then, so it never looks like a player edit.
    internal static int SuppressEditNotes { get; set; }
    internal static bool Active { get; private set; }

    internal static void Install(Action<string> log)
    {
        Active = false;
        _recordedTowns.Clear();
        var behavior = AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.GarrisonBehavior");
        if (behavior == null || AccessTools.TypeByName("CoopModPatch.Adapters.ImprovedGarrisons.IGBridge") != null)
            return;
        var main = AccessTools.TypeByName("ImprovedGarrisons.Main");
        _settingsType = AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.SaveData.DataTypes.GarrisonSettings");
        _behavior = main?.GetProperty("GarrisonBehavior", AccessTools.all);
        _partyManager = main?.GetProperty("PartyManagement", AccessTools.all);
        _partySizeLimit = _partyManager?.PropertyType.GetMethods(AccessTools.all).FirstOrDefault(m =>
            m.Name == "GetPartySizeLimit" && m.ReturnType == typeof(int) && m.GetParameters().Length == 1);
        _towns = behavior.GetProperty("SettlementSettingsData", AccessTools.all);
        if (_behavior == null || _towns == null || _settingsType?.GetConstructor(Type.EmptyTypes) == null) return;
        var fields = Names.Select(n => _settingsType.GetProperty(n)).ToArray();
        for (int i = 0; i < fields.Length; i++)
            if (fields[i]?.CanRead != true || fields[i]?.CanWrite != true ||
                fields[i]!.PropertyType != (i == 0 ? typeof(int) : typeof(bool))) return;
        _fields = fields.Select(f => f!).ToArray();
        _townSettings = behavior.GetMethod("GetTownSettings", AccessTools.all, null, new[] { typeof(Town) }, null);
#if COOP_COMPAT_SERVER
        if (_townSettings == null) return;
        const string owner = "coodsz.coopcompat.ig.recruitment";
        if (Harmony.GetPatchInfo(_townSettings)?.Owners.Contains(owner) != true)
            new Harmony(owner).Patch(_townSettings, prefix: new HarmonyMethod(typeof(GarrisonRecruitment), nameof(UsePlayerTown)));
#endif
        Active = true;
        log("Improved Garrisons standalone recruitment synchronization ready.");
#if !COOP_COMPAT_SERVER
        GarrisonRecruitmentEdits.Install(log);
        GarrisonRecruitmentPanel.Install(log);
#endif
    }

    internal static void Stop(Action<string> log, Exception error)
    {
        Active = false;
        log("Improved Garrisons recruitment synchronization stopped: " + error.GetBaseException().Message);
    }

    internal static object? Settings(Town town, bool create)
    {
        var instance = _behavior?.GetValue(null);
        if (instance == null || _towns?.GetValue(instance) is not IDictionary rows) return null;
        // IG itself indexes this local dictionary by the localized town name.
        // Only the language-independent Settlement.StringId crosses the network.
        var key = town.Name?.ToString();
        if (string.IsNullOrWhiteSpace(key)) return null;
        object? row = rows.Contains(key) ? rows[key] : null;
#if COOP_COMPAT_SERVER
        var saves = GarrisonSession.SavedTowns?.Invoke();
        if (saves != null && saves.ContainsKey(town.Settlement.StringId))
            NoteRecorded(town.Settlement.StringId);
        if (saves != null && !saves.ContainsKey(town.Settlement.StringId) &&
            RecordWasCleared(town.Settlement.StringId))
        {
            // The campaign record is gone. Consume the marker even when the old row was
            // already removed, so the fresh row created below is not deleted on the next lookup.
            _recordedTowns.Remove(town.Settlement.StringId);
            if (row != null)
            {
                rows.Remove(key);
                _restored.Remove(row);
                row = null;
            }
        }
        else if (row != null && _restored.TryGetValue(row, out _))
            return row;
        string? clan = town.Settlement.OwnerClan?.StringId;
        int[]? restored = clan != null && saves != null && saves.TryGetValue(town.Settlement.StringId, out var record)
            ? GarrisonRecruitmentRules.Decode(clan, record) : null;
        create |= restored != null;
#endif
        if (row == null && create)
        {
            row = Activator.CreateInstance(_settingsType!);
            rows.Add(key, row);
        }
#if COOP_COMPAT_SERVER
        if (row != null && restored != null)
        {
            SuppressEditNotes++;
            try
            {
                for (int i = 0; i < restored.Length; i++) Set(row, i + 1, restored[i]);
            }
            finally { SuppressEditNotes--; }
            _restored.Add(row, new object());
            Console.WriteLine("[Coodsz Coop Compat] Restored IG " + town.Settlement.StringId +
                " MaxRecruitThreshold=" + restored[0] + " EnableRecruitFromRegion=" + restored[1]);
        }
#endif
        return row;
    }

    // The settings IG uses for a fief right now, without storing anything: the fief's stored row
    // when it has one, else IG's own answer, else what a new row would hold.
    internal static int[]? Effective(Town town)
    {
        var row = Settings(town, false);
        var instance = _behavior?.GetValue(null);
        if (row == null && instance != null && _townSettings != null)
        {
            try { row = _townSettings.Invoke(instance, new object[] { town }); }
            catch (TargetInvocationException) { row = null; }
        }
        if (_settingsType == null) return null;
        if (row == null || !_settingsType.IsInstanceOfType(row))
            row = Activator.CreateInstance(_settingsType);
        var values = Read(row!);
        // IG's config file can hold a negative default. It recruits nothing then, like zero.
        if (values[0] < 0) values[0] = 0;
        return values;
    }

    // The highest limit IG's own panel can put on a fief. "Reset Settings" writes the player's
    // default, which IG's config menu lets go to 2500. The fief slider (RecruitmentUIVM) stops
    // at the garrison party's size limit, which only matters here when that is higher.
    internal static int LimitBound(Town town)
    {
        int bound = 2500;
        var party = town.GarrisonParty?.Party;
        var manager = _partyManager?.GetValue(null);
        if (party == null || manager == null || _partySizeLimit == null) return bound;
        try
        {
            if (_partySizeLimit.Invoke(manager, new object[] { party }) is int size && size > bound) bound = size;
        }
        catch (TargetInvocationException)
        {
        }
        return bound;
    }

    // Towns this process has already written or restored. A later missing record is a transfer.
    private static readonly HashSet<string> _recordedTowns = new();

    internal static void NoteRecorded(string townId)
    {
        if (!string.IsNullOrEmpty(townId)) _recordedTowns.Add(townId);
    }

    internal static bool RecordWasCleared(string townId) =>
        !string.IsNullOrEmpty(townId) && _recordedTowns.Contains(townId);

    // Drop the in-memory IG row so a new owner does not read the previous clan's values.
    internal static void InvalidateTown(Town? town)
    {
        if (town?.Settlement == null) return;
        // IG's owner hook may already have deleted the row. The marker still has to go,
        // or the new owner's fresh row is deleted on the next lookup.
        _recordedTowns.Remove(town.Settlement.StringId);
        if (!Active) return;
        var instance = _behavior?.GetValue(null);
        if (instance == null || _towns?.GetValue(instance) is not IDictionary rows) return;
        var key = town.Name?.ToString();
        if (string.IsNullOrWhiteSpace(key) || !rows.Contains(key)) return;
        var row = rows[key];
        rows.Remove(key);
#if COOP_COMPAT_SERVER
        if (row != null) _restored.Remove(row);
#else
        _ = row;
#endif
    }

#if COOP_COMPAT_SERVER
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> _restored = new();

    // The dedicated server's main hero owns no player fiefs. IG would otherwise use NPC defaults
    // for a real player's town even after an authorized order populated the town's settings.
    private static bool UsePlayerTown(Town __0, ref object __result)
    {
        if (!Active || __0 == null || Settings(__0, false) is not { } stored) return true;
        __result = stored;
        return false;
    }
#endif
    internal static bool Valid(int field, int value) => GarrisonRecruitmentRules.Valid(field, value);

    internal static int[] Read(object row) => _fields.Select(f => Convert.ToInt32(f.GetValue(row))).ToArray();

    internal static void Set(object row, int field, int value) =>
        _fields[field - 1].SetValue(row, field == 1 ? (object)value : value != 0);
}
