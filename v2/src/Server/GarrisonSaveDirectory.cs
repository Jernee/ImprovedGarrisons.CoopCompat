using System;
using System.IO;
using System.Linq;
using HarmonyLib;

namespace CoodszCoopCompat;

internal static class GarrisonSaveDirectory
{
    internal static void Install(Action<string> log, bool finalAttempt = false)
    {
        if (_installed) return;
        var type = AccessTools.TypeByName("ImprovedGarrisons.SaveSystem.FilePaths.IGSaveFilePath");
        var getter = type?.GetProperty("SaveFilesPath", AccessTools.all)?.GetGetMethod(true);
        if (getter == null || getter.ReturnType != typeof(string))
        {
            if (finalAttempt) log("Improved Garrisons save directory getter is unavailable.");
            return;
        }

        // The official host supplies its own save root to the engine. IG's normal
        // getter asks the client's platform file helper for the Documents directory.
        var root = Environment.GetEnvironmentVariable("BANNERLORD_USER_DIR");
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
        {
            if (finalAttempt) log("Improved Garrisons could not find the dedicated server data directory.");
            return;
        }

        string directory = Path.Combine(root, "ImprovedGarrisons", "Saves");
        try
        {
            Directory.CreateDirectory(directory);
            _directory = directory;
            const string owner = "coodsz.coopcompat.ig.savedirectory";
            if (Harmony.GetPatchInfo(getter)?.Owners.Contains(owner) != true)
                new Harmony(owner).Patch(getter, prefix: new HarmonyMethod(typeof(GarrisonSaveDirectory), nameof(UseServerDirectory)));
            _installed = true;
            log("Improved Garrisons is using the dedicated server save directory.");
        }
        catch (Exception e)
        {
            log("Improved Garrisons could not prepare its save directory: " + e.GetBaseException().Message);
        }
    }

    private static bool _installed;
    private static string _directory = "";
    private static bool UseServerDirectory(ref string __result)
    {
        __result = _directory;
        return false;
    }
}
