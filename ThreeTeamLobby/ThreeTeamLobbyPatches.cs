using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ThreeTeamLobby
{
    /// <summary>
    /// Shared helper: returns true when the current online match is a team game mode.
    /// </summary>
    internal static class ThreeTeamLobbyHelpers
    {
        internal static bool IsTeamGame()
        {
            OnlineLobby lobby = Globals.online_lobby;
            if (lobby?.match == null) return false;

            MatchType matchType = lobby.match.matchType;
            return matchType == MatchType.PartyOnlyTeams
                || matchType == MatchType.TournamentTeams
                || matchType == MatchType.CasualTeams;
        }
    }

    /// <summary>
    /// Remaps human players sitting in the centre column of the online lobby team selector
    /// (team=0 / TeamColor.None) to Yellow (team=3) at game start.
    /// </summary>
    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.AddPlayer))]
    internal static class ThreeTeamLobbyPatch
    {
        static void Prefix(ref int team)
        {
            // Only remap for match types where players explicitly choose teams.
            // CasualFFA, PartyOnly, etc. keep team=0 meaning "no team".
            if (!ThreeTeamLobbyHelpers.IsTeamGame()) return;

            if (team == 0)
            {
                team = (int)TeamColor.Yellow; // 3
                Plugin.Log?.LogDebug("[ThreeTeamLobby] Remapped middle-position player (team=0) → Yellow (team=3).");
            }
        }
    }

    /// <summary>
    /// Spreads bot lobby UI cards across all three columns (Red / centre-Yellow / Blue)
    /// proportionally so the pre-game lobby reflects the three-team split.
    ///
    /// DetermineBotsForOnlineUI returns a List&lt;TeamColor&gt; where each entry drives
    /// the column a bot card is placed in: Red=left, None=centre, Blue=right.
    /// The NetworkManager.AddPlayer patch already remaps None→Yellow at game time,
    /// so using TeamColor.None here gives correct visuals AND correct in-game teams.
    /// </summary>
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.DetermineBotsForOnlineUI))]
    internal static class Patch_DetermineBotsForOnlineUI
    {
        static void Postfix(List<TeamColor> __result)
        {
            Plugin.Log?.LogDebug($"[ThreeTeamLobby] DetermineBotsForOnlineUI postfix fired. Result count: {__result?.Count ?? -1}");
            if (__result == null || __result.Count == 0) return;

            // Check party controllers to detect game mode.
            // DetermineBotsForOnlineUI runs before match is set, so we cannot use
            // IsTeamGame() here.  Instead, check whether any human has chosen Red
            // or Blue — if nobody has, it is either FFA or everyone is still
            // unassigned, and there is nothing to redistribute.
            var allControllers = Globals.online_lobby?.party?.clients?.Values
                ?.Where(c => !c.isSpectator)
                ?.SelectMany(c => c.controllers)
                ?.ToList();
            if (allControllers == null || allControllers.Count == 0) return;

            if (!allControllers.Any(c => c.team == (int)TeamColor.Red || c.team == (int)TeamColor.Blue))
            {
                Plugin.Log?.LogDebug("[ThreeTeamLobby] DetermineBotsForOnlineUI: no teamed humans, skipping.");
                return;
            }

            // Count humans per column (middle-column players transmit team=0 = None).
            int redH    = allControllers.Count(c => c.team == (int)TeamColor.Red);
            int blueH   = allControllers.Count(c => c.team == (int)TeamColor.Blue);
            int yellowH = allControllers.Count(c => c.team == (int)TeamColor.None
                                                 || c.team == (int)TeamColor.Yellow);

            int nBots   = __result.Count;
            int total   = allControllers.Count + nBots;
            int perTeam = total / 3;
            int extra   = total % 3; // 0-2 extra slots; give them to Red then Blue (not Yellow)

            int redTarget    = perTeam + (extra > 0 ? 1 : 0);
            int blueTarget   = perTeam + (extra > 1 ? 1 : 0);
            int yellowTarget = perTeam;

            // Bots needed = team target minus humans already on that team.
            int redBots    = System.Math.Max(0, redTarget    - redH);
            int blueBots   = System.Math.Max(0, blueTarget   - blueH);
            int yellowBots = System.Math.Max(0, yellowTarget - yellowH);

            // Normalise total to exactly nBots (handles over- or under-represented teams).
            while (redBots + blueBots + yellowBots < nBots) yellowBots++;
            while (redBots + blueBots + yellowBots > nBots && yellowBots > 0) yellowBots--;
            while (redBots + blueBots + yellowBots > nBots && redBots    > 0) redBots--;
            while (redBots + blueBots + yellowBots > nBots && blueBots   > 0) blueBots--;

            // Rebuild the result list in-place.
            // OnlineLobbyParty.Display puts team!=Red && team!=Blue in the centre
            // column, so TeamColor.None is the correct value for Yellow-column bots.
            __result.Clear();
            for (int i = 0; i < redBots;    i++) __result.Add(TeamColor.Red);
            for (int i = 0; i < blueBots;   i++) __result.Add(TeamColor.Blue);
            for (int i = 0; i < yellowBots; i++) __result.Add(TeamColor.None);

            Plugin.Log?.LogDebug($"[ThreeTeamLobby] DetermineBotsForOnlineUI: Red={redBots} Blue={blueBots} Yellow={yellowBots}");
        }
    }

    /// <summary>
    /// Before DetermineTeams finalises team groupings, reassign ~1/3 of AI players
    /// to TeamColor.Yellow.  This is necessary because the server transmits every bot
    /// as team=1 (Red) or team=2 (Blue); DetermineBotsForOnlineUI only drives the
    /// lobby UI card positions, not the actual teamColor stored on each Player object.
    /// </summary>
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.DetermineTeams))]
    internal static class Patch_DetermineTeams
    {
        static void Prefix()
        {
            Plugin.Log?.LogDebug("[ThreeTeamLobby] DetermineTeams prefix fired.");

            // Only run during online team matches, not in the local PlayerSelection lobby.
            OnlineLobby lobby = Globals.online_lobby;
            if (lobby?.match == null)
            {
                Plugin.Log?.LogDebug("[ThreeTeamLobby] DetermineTeams: lobby.match is null, skipping.");
                return;
            }
            if (!ThreeTeamLobbyHelpers.IsTeamGame())
            {
                Plugin.Log?.LogDebug($"[ThreeTeamLobby] DetermineTeams: not a team game ({lobby.match.matchType}), skipping.");
                return;
            }

            var bots   = PlayerManager.players.Values.Where(p => p.inputType == InputType.AI).ToList();
            var humans = PlayerManager.players.Values.Where(p => p.inputType != InputType.AI).ToList();

            Plugin.Log?.LogDebug($"[ThreeTeamLobby] DetermineTeams: found {bots.Count} bot(s), {humans.Count} human(s).");

            if (bots.Count == 0) return;

            // Guard against double-application.
            if (bots.Any(p => p.teamColor == TeamColor.Yellow))
            {
                Plugin.Log?.LogDebug("[ThreeTeamLobby] DetermineTeams: bots already have Yellow, skipping.");
                return;
            }

            // Compute balanced 3-team bot distribution, accounting for existing
            // human team assignments.  Extras (total % 3) go to Red then Blue so
            // that Yellow (the new third team) starts at the base target size.
            int redH    = humans.Count(p => p.teamColor == TeamColor.Red);
            int blueH   = humans.Count(p => p.teamColor == TeamColor.Blue);
            int yellowH = humans.Count(p => p.teamColor == TeamColor.Yellow);

            int nBots        = bots.Count;
            int totalPlayers = humans.Count + nBots;
            int perTeam      = totalPlayers / 3;
            int extra        = totalPlayers % 3;

            int redTarget    = perTeam + (extra > 0 ? 1 : 0);
            int blueTarget   = perTeam + (extra > 1 ? 1 : 0);
            int yellowTarget = perTeam;

            int redBots    = System.Math.Max(0, redTarget    - redH);
            int blueBots   = System.Math.Max(0, blueTarget   - blueH);
            int yellowBots = System.Math.Max(0, yellowTarget - yellowH);

            while (redBots + blueBots + yellowBots < nBots) yellowBots++;
            while (redBots + blueBots + yellowBots > nBots && yellowBots > 0) yellowBots--;
            while (redBots + blueBots + yellowBots > nBots && redBots    > 0) redBots--;
            while (redBots + blueBots + yellowBots > nBots && blueBots   > 0) blueBots--;

            // Assign team colors to bot Player objects (Player is a class so this
            // mutates the actual object in PlayerManager.players).
            int ri = 0, bi = 0, yi = 0;
            foreach (var bot in bots)
            {
                TeamColor newColor;
                if      (ri < redBots    && (bot.teamColor == TeamColor.Red   || yi >= yellowBots)) { newColor = TeamColor.Red;    ri++; }
                else if (bi < blueBots   && (bot.teamColor == TeamColor.Blue  || yi >= yellowBots)) { newColor = TeamColor.Blue;   bi++; }
                else if (yi < yellowBots)                                                            { newColor = TeamColor.Yellow; yi++; }
                else if (ri < redBots)                                                               { newColor = TeamColor.Red;    ri++; }
                else                                                                                 { newColor = TeamColor.Blue;   bi++; }

                if (bot.teamColor != newColor)
                {
                    Plugin.Log?.LogDebug($"[ThreeTeamLobby] Reassigned bot '{bot.name}': {bot.teamColor} → {newColor}.");
                    bot.teamColor = newColor;
                }
            }
        }
    }

    /// <summary>
    /// GameUtility.GetTeamColors and GetTeamName both access match.teams[team-1]
    /// guarded only by Count >= 2, so they crash with ArgumentOutOfRangeException
    /// when team = 3 (Yellow) but match.teams has fewer than 3 entries.
    ///
    /// GetTeamColors Prefix returns null early; callers fall back to
    /// GetTeamColor(TeamColor) which natively handles Yellow.
    ///
    /// GetTeamName Prefix returns null/skip so the method falls back to
    /// Enum.GetNames(typeof(TeamColor))[3] + " Team" = "Yellow Team".
    /// </summary>
    [HarmonyPatch(typeof(GameUtility), nameof(GameUtility.GetTeamColors))]
    internal static class Patch_GameUtility_GetTeamColors
    {
        static bool Prefix(int team, ref Color[] __result)
        {
            if (!Globals.online) return true;

            var teams = Globals.online_lobby?.match?.teams;
            if (teams != null && team > 0 && team > teams.Count)
            {
                __result = null;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GameUtility), nameof(GameUtility.GetTeamName))]
    internal static class Patch_GameUtility_GetTeamName
    {
        static bool Prefix(int team, ref string __result)
        {
            if (!Globals.online) return true;

            var teams = Globals.online_lobby?.match?.teams;
            if (teams != null && team > 0 && team > teams.Count)
            {
                // Fall through to the Enum.GetNames path by pretending we're offline.
                // Replicate the fallback: Enum.GetNames(typeof(TeamColor))[team] + " Team"
                var names = System.Enum.GetNames(typeof(TeamColor));
                __result = (team < names.Length ? names[team] : "Team " + team) + " Team";
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// RoundRecapManager.Initialize() loops for (i = 1; i &lt;= 3; i++) to set up
    /// the "Team Scores" UI slots, but the game prefab only ships with 2 children
    /// (index 0 = Red, index 1 = Blue).  When Yellow players exist (i = 3),
    /// transform.GetChild(2) throws ArgumentOutOfRangeException at [0x0082c].
    ///
    /// This Prefix clones the Red slot to create a 3rd child (index 2) before
    /// Initialize() runs, so GetChild(2) succeeds.
    ///
    /// For online games it also ensures match.teams has at least 3 entries by
    /// appending null; Initialize()'s existing `if (matchTeam != null)` guard
    /// then safely skips the per-team colour/name assignment for Yellow without
    /// crashing on match.teams[2].
    /// </summary>
    [HarmonyPatch(typeof(RoundRecapManager), nameof(RoundRecapManager.Initialize))]
    internal static class Patch_RoundRecapManager_Initialize
    {
        static void Prefix(RoundRecapManager __instance)
        {
            // Only patch when a Yellow team is actually present.
            bool hasYellowPlayers = PlayerManager.players.Values
                .Any(p => p.teamColor == TeamColor.Yellow);
            if (!hasYellowPlayers) return;

            // "Team Scores" lives at base.transform.GetChild(1).Find("Team Scores").
            // It has children: index 0 = Red slot, index 1 = Blue slot.
            // Add a 3rd child (index 2) for Yellow by cloning the Red slot.
            Transform teamScoresRoot = __instance.transform.GetChild(1)
                                                 ?.Find("Team Scores");
            if (teamScoresRoot != null && teamScoresRoot.childCount < 3)
            {
                // Clone the Red slot as the Yellow slot.
                GameObject yellowSlot = Object.Instantiate(
                    teamScoresRoot.GetChild(0).gameObject, teamScoresRoot);

                // Position the new slot using the same spacing as Red→Blue so the
                // three slots sit side-by-side rather than stacking on Red.
                RectTransform rt0 = teamScoresRoot.GetChild(0).GetComponent<RectTransform>();
                RectTransform rt1 = teamScoresRoot.GetChild(1).GetComponent<RectTransform>();
                RectTransform rtY = yellowSlot.GetComponent<RectTransform>();
                if (rt0 != null && rt1 != null && rtY != null)
                {
                    Vector2 step = rt1.anchoredPosition - rt0.anchoredPosition;
                    rtY.anchoredPosition = rt1.anchoredPosition + step;
                }
                Plugin.Log?.LogDebug("[ThreeTeamLobby] RoundRecapManager.Initialize prefix: added Yellow Team Scores UI slot.");
            }

            // Online path: Initialize() and GetTeamColors() access match.teams[i-1] for
            // i = 1..3 but the guard is `Count >= 2`, not `Count >= i`.
            // Pad to 3 entries with an empty MatchTeam (NOT null) so that
            // match.teams[2] exists and is not null.  GetColorsFromHex(null)
            // safely returns null → GetColorsByIndex falls back to GetTeamColor()
            // for the default Yellow colour.  Initialize()'s `colorsRealz==null`
            // guard also skips the per-team background-colour assignment for Yellow.
            var match = Globals.online_lobby?.match;
            if (match?.teams != null && match.teams.Count < 3)
            {
                match.teams.Add(new OnlineLobby.MatchTeam());
                Plugin.Log?.LogDebug("[ThreeTeamLobby] RoundRecapManager.Initialize prefix: padded match.teams to 3 entries.");
            }
        }
    }
}
