# LateJoinFix

A host-side BepInEx/Harmony plugin that keeps a Lethal Company lobby joinable **only while the ship is in orbit**.

This is a test build (0.0.2). The behaviour is re-implemented around [LateCompany](https://thunderstore.io/c/lethal-company/p/anormaltwig/LateCompany/) by anormaltwig, which is deprecated; no LateCompany code or files are used or redistributed. The plugin icon is the original artwork by anormaltwig with a `FIX` badge added, and remains credited to its author.

The Thunderstore page text lives in [`package/README.md`](package/README.md).

## What it does

- Blocks the vanilla `LeaveLobbyAtGameStart` so the Steam lobby survives the start of a run.
- Reopens the lobby when the ship is back in orbit, and closes it on lever pull / ship leave.
- Strips only the `Game has already started!` rejection reason, so full lobbies, version mismatches and kicks still reject normally.
- Hard cut: on lever pull it closes the lobby, sets `disallowConnection`, and disconnects clients that have been approved but are not yet real players.
- Chat notices for joining / someone joining / join rejected.
- Repairs invisible late joiners (mainly an issue with MoreCompany).
- Optional cutscene guard and end-of-game stats cleanup.

## Requirements

- .NET SDK 8 (the project targets `netstandard2.1`)
- Lethal Company V81 assemblies (`Assembly-CSharp.dll`, `Unity.Netcode.Runtime.dll`, Unity modules)
- BepInEx 5 (`BepInEx.dll`, `0Harmony.dll`)

## Build

The project resolves paths from two MSBuild properties, both overridable:

```powershell
dotnet build -c Release `
  -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Lethal Company" `
  -p:BepInExCore="C:\path\to\profile\BepInEx\core"
```

`GameDir` defaults to `D:\Steam\steamapps\common\Lethal Company`; `BepInExCore` defaults to `$(GameDir)\BepInEx\core`. When you use a mod manager that keeps BepInEx inside the profile, point `BepInExCore` at that profile's `BepInEx\core` folder.

Output: `dist/LateJoinFix.dll`.

## Layout

```
src/Plugin.cs          plugin entry, config, state machine, hard cut, chat notices
src/LobbyPatches.cs    Harmony patches for the lobby / connection entry points
src/VisibilityFix.cs   invisible late-join repair
src/ChatNotices.cs     client-side join / rejected notices
src/StatsFix.cs        end-of-game stats cleanup
package/               Thunderstore package: manifest, README, CHANGELOG, icon, DLL
```

## Patched members

`GameNetworkManager.LeaveLobbyAtGameStart`, `GameNetworkManager.ConnectionApproval`,
`StartOfRound.StartGame`, `StartOfRound.ShipLeave`, `StartOfRound.SetShipReadyToLand`,
`StartOfRound.OnPlayerDC`, `StartOfRound.OnPlayerConnectedClientRpc`,
`GameNetworkManager.StartClient`, `GameNetworkManager.OnLocalClientConnectionDisapproved`,
`HUDManager.FillEndGameStats`.

Orbit detection is `inShipPhase && !shipHasLanded && !shipIsLeaving`, re-checked every 0.5 s as a fallback.

## License

MIT for the code. The icon is anormaltwig's artwork and is not covered by that license.
