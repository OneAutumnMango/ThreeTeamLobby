using BepInEx;
using BepInEx.Logging;
using MageQuitModFramework.Modding;
using MageQuitModFramework.UI;
using HarmonyLib;

namespace ThreeTeamLobby
{
    [BepInPlugin("com.magequit.threeteamlobby", "ThreeTeamLobby", "1.0.0")]
    [BepInDependency("com.magequit.modframework", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance { get; private set; }
        public static ManualLogSource Log;
        private ModuleManager _moduleManager;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Log.LogInfo("ThreeTeamLobby loading...");

            string modDisplayName = "ThreeTeamLobby";
            _moduleManager = ModManager.RegisterMod(modDisplayName, "com.magequit.threeteamlobby");
            _moduleManager.RegisterModule(new ThreeTeamLobbyModule());

            ModUIRegistry.RegisterMod(
                modDisplayName,
                "Adds yellow team support for 3-team lobbies.",
                BuildModUI,
                priority: 20
            );

            Log.LogInfo("ThreeTeamLobby loaded!");
        }

        private void BuildModUI()
        {
            UIComponents.Label("Yellow team support is enabled for team games.");
        }
    }
}
