using System;
using System.Collections.Generic;
using LiteNetLib;
using TaleWorlds.CampaignSystem;

// Stand ins for the pack's own pieces that need the game or Harmony: the session, the panel
// paint and the IG edit hooks. The harness drives edits the way the hooks report them.

namespace CoodszCoopCompat
{
    public static class GarrisonSession
    {
        // Which clan each connected player plays. Reset by every harness case.
        internal static readonly Dictionary<NetPeer, Clan> Peers = new();

        internal static Func<object, Clan?> ClanOf { get; set; } =
            peer => peer is NetPeer netPeer && Peers.TryGetValue(netPeer, out var clan) ? clan : null;

        internal static Func<IDictionary<string, string>>? SavedTowns { get; set; }
    }

    internal static class GarrisonRecruitmentPanel
    {
        internal static int Paints { get; private set; }

        internal static string? LastTownId { get; private set; }

        internal static void Install(Action<string> log)
        {
        }

        internal static void Paint(string? townId, int[] values)
        {
            Paints++;
            LastTownId = townId;
        }

        internal static void Reset()
        {
            Paints = 0;
            LastTownId = null;
        }
    }

    internal static class GarrisonRecruitmentEdits
    {
        internal static void Install(Action<string> log)
        {
        }
    }
}
