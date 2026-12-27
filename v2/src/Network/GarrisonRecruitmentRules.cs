using System;
using System.Globalization;
using System.Linq;

namespace CoodszCoopCompat;

internal static class GarrisonRecruitmentRules
{
    // IDs are one-based and shared by the wire format and version-one campaign records.
    internal static readonly string[] Names = {
        "MaxRecruitThreshold", "EnableRecruitFromRegion", "EnablePrisonerRecruitment",
        "VanillaRecruitment", "RecruitOnlyEliteUnits", "AllowPrisonerRecruitAboveThreshold",
        "PrisonerRecruitmentIgnoresTemplate", "RecruitmentFollowsTemplate"
    };

    // The limit is any number from zero up, like IG's own setter takes. Its panel slider goes up
    // to the garrison's size and its config menu up to 2500. The other settings are off or on.
    internal static bool Valid(int field, int value) => field >= 1 && field <= Names.Length &&
        value >= 0 && (field == 1 || value <= 1);

    internal static string Encode(string clan, int[] values) =>
        clan + "|" + string.Join(",", values.Select(n => n.ToString(CultureInfo.InvariantCulture)));

    internal static int[]? Decode(string clan, string record)
    {
        int separator = record.LastIndexOf('|');
        if (separator < 1 || !string.Equals(clan, record.Substring(0, separator), StringComparison.Ordinal)) return null;
        var parts = record.Substring(separator + 1).Split(',');
        if (parts.Length != Names.Length) return null;
        var values = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i]) ||
                !Valid(i + 1, values[i])) return null;
        return values;
    }
}
