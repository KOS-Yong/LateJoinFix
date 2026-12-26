# LateJoinFix

A community fix that re-implements orbit-only late joining for Lethal Company V81. It is built around **anormaltwig**'s [LateCompany](https://thunderstore.io/c/lethal-company/p/anormaltwig/LateCompany/) (deprecated), but is not affiliated with, endorsed by, or an official continuation of that project.

**AI generated, reviewed by hand.** The code and the text were produced with AI assistance and then reviewed manually. The mod has been tested in vanilla multiplayer — host hosting, a client joining in orbit, and a join attempt after the lever — and works as described. When reporting an issue, attach `BepInEx\LogOutput.log`; this mod's lines are tagged `[LateJoinFix]`.

## What it does

- **Joins only in orbit** — the lobby stays open while the ship is in orbit before the first descent.
- **Closed after the lever** — pulling the lever shuts the lobby for the rest of the run, so late joiners no longer end up on a black loading screen.
- **Hard cut** — connections still mid-handshake are rejected the moment the lever is pulled; players already in the round are untouched.
- **Chat notices** — joining, someone joining and join rejected, in yellow by default.
- **Invisible join repair** — fixes invisible late joiners and missing radar names, mainly with MoreCompany installed.
- **Cleanup** — players who left are removed from the end-of-game stats and from the avatar rows at the bottom left.

## Requirements

`BepInEx-BepInExPack-5.4.2100` only, already declared in `manifest.json`. Only the host needs this mod.

## Install

Install BepInExPack and this mod through your mod manager, then launch the game. Config is created at `BepInEx/config/cn.wesley.orbitlatejoin.cfg` — English keys, groups `01`–`10`; on-screen and chat text follow `Language` (`en` / `cn`). Uninstall by removing `BepInEx/plugins/LateJoinFix/`.

## Notes

- Target version: **Lethal Company V81**.
- The cutscene guard is off by default.
- The icon is anormaltwig's original artwork with a `FIX` badge added; credit stays with the original author.

Source: https://github.com/KOS-Yong/LateJoinFix · MIT
