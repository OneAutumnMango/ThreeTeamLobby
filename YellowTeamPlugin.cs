using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace MageQuitYellowTeam
{
    // ─────────────────────────────────────────────────────────────────────────
    // Yellow Team Support — BepInEx + Harmony patch for MageQuit
    //
    // What this does:
    //   In online team games, players sitting at the "middle" position in the
    //   lobby team selector are stored as team=0 (None).  This patch intercepts
    //   the point where that value is written to each player's teamColor and
    //   swaps 0 → Yellow (3) for team-mode match types only.
    //
    //   FFA games are unaffected because the remap only fires for
    //   PartyOnlyTeams and TournamentTeams match types.
    //
    //   Nothing is sent differently to the server; team=0 continues to be
    //   transmitted as normal.  The remap happens locally, after the server
    //   value arrives, inside NetworkManager.AddPlayer().
    //
    //   TeamColor.Yellow=3 already exists in the game and is fully supported
    //   by couch play — BattleManager, PlayerManager.DetermineTeams(), spawn
    //   points, and scoring all handle it correctly without further patches.
    //
    // Patched method:
    //   NetworkManager.AddPlayer(int index, string name, int[] wardrobe,
    //       int team, float[] stats, string colors, string teamName,
    //       RankedDivision? previousDivision, int? userId)
    // ─────────────────────────────────────────────────────────────────────────

    [BepInPlugin(
        "com.bowlcutstudios.magequit.yellowteam",
        "Yellow Team Support",
        "1.0.0")]
    public class YellowTeamPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("Yellow Team Support: applying patches...");
            var harmony = new Harmony("com.bowlcutstudios.magequit.yellowteam");
            harmony.PatchAll(typeof(YellowTeamPlugin).Assembly);
            Log.LogInfo("Yellow Team Support: all patches applied.");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Patch: NetworkManager.AddPlayer
    //
    // AddPlayer is called once per player during match setup, before
    // PrepareStartGame() calls PlayerManager.DetermineTeams().
    //
    // By remapping team=0 → 3 here, DetermineTeams() subsequently sees
    // TeamColor.Yellow and creates the third team automatically — no further
    // patches needed.
    //
    // The remap is guarded by match type so FFA games (where team=0 means
    // "no team") are left completely unchanged.
    // ─────────────────────────────────────────────────────────────────────────

    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.AddPlayer))]
    internal static class Patch_NetworkManager_AddPlayer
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
                YellowTeamPlugin.Log.LogDebug(
                    "[YellowTeam] Remapped middle-position player (team=0) → Yellow (team=3).");
            }
        }
    }
}
