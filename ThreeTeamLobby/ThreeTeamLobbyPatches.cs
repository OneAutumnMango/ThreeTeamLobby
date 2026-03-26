using HarmonyLib;

namespace ThreeTeamLobby
{
    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.AddPlayer))]
    internal static class ThreeTeamLobbyPatch
    {
        static void Prefix(ref int team)
        {
            // Only remap for match types where players explicitly choose teams.
            // CasualFFA, PartyOnly, etc. keep team=0 meaning "no team".
            OnlineLobby lobby = Globals.online_lobby;
            if (lobby?.match == null) return;

            MatchType matchType = lobby.match.matchType;
            bool isTeamGame = matchType == MatchType.PartyOnlyTeams
                           || matchType == MatchType.TournamentTeams
                           || matchType == MatchType.CasualTeams;

            if (isTeamGame && team == 0)
            {
                team = (int)TeamColor.Yellow; // 3
                ThreeTeamLobby.Plugin.Log?.LogDebug("[ThreeTeamLobby] Remapped middle-position player (team=0) → Yellow (team=3).");
            }
        }
    }
}
