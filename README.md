# ThreeTeamLobby Mod

Adds yellow team support for 3-team lobbies in MageQuit.

## Features
- Remaps players in the middle lobby position (team=0) to Yellow (team=3) for team-based match types.
- No effect on FFA or non-team games.
- Uses MageQuitModFramework for modularity and UI integration.

## Structure
- `Plugin.cs`: BepInEx entry point, registers the module and UI.
- `ThreeTeamLobby/ThreeTeamLobbyModule.cs`: Implements the module logic.
- `ThreeTeamLobby/Patches/NetworkManagerPatches.cs`: Harmony patch for team remapping.

## Build
Reference MageQuitModFramework and dependencies from MageKit/lib.

```
dotnet build
```

## Usage
- Load the mod with BepInEx.
- In team games, the yellow team will be available for players in the middle lobby slot.
