using HarmonyLib;
using MageQuitModFramework.Modding;

namespace ThreeTeamLobby
{
    public class ThreeTeamLobbyModule : BaseModule
    {
        public override string ModuleName => "ThreeTeamLobby";

        protected override void OnLoad(Harmony harmony)
        {
            PatchGroup(harmony, typeof(ThreeTeamLobby.ThreeTeamLobbyPatch));
        }

        protected override void OnUnload(Harmony harmony)
        {
            harmony.UnpatchSelf();
        }
    }
}
