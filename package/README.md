# LateJoinFix

**Test build.** Version 0.0.1 is a test release, not a stable one. Every check has only been verified at source level and by compiling against V81 — it has **not** been through large-scale multiplayer testing. Behaviour may break with future game updates or other mods. When reporting an issue, please attach `BepInEx\LogOutput.log`; the lines tagged `[延迟加入修复]` are this mod's records.

> This is a third-party fix built around **anormaltwig**'s [LateCompany](https://thunderstore.io/c/lethal-company/p/anormaltwig/LateCompany/) (v1.0.18, marked deprecated on Thunderstore). It is not affiliated with, endorsed by, or an official continuation of that project.

A community fix that re-implements orbit-only late joining for Lethal Company V81: the lobby reopens only while the ship is in orbit, connections are cut the instant the host pulls the lever, chat notices tell everyone what is happening, and invisible late joins are repaired. Not yet battle-tested in large lobbies.

## Why this exists

LateCompany dropped "join while the ship is landed" back in v1.0.15 because of desync problems, then the project stopped being updated and was marked deprecated. Three things it left behind were never fixed:

- Late joiners can be invisible in the round and missing from the radar (much more common with MoreCompany installed).
- There is no way to stop accepting connections the moment the host pulls the lever — you have to wait until the next orbit.
- Nothing is shown in chat while joining or when a join is rejected, so neither host nor client knows what happened.

This mod rebuilds the "joinable only in orbit" behaviour on V81 and adds those three missing pieces.

## Relationship to LateCompany

- **No LateCompany files are modified or redistributed.** The behaviour is re-implemented from scratch; the two can be installed side by side.
- LateCompany is **not** a hard dependency. It is deprecated, so forcing everyone to download a dead package would be a bad trade. Install v1.0.18 yourself if you still want it.
- When both are installed they patch the same set of entry points and **this mod takes over those decisions**. If you see duplicated chat notices, turn off group `07` in this mod's config.
- The icon is the original artwork by anormaltwig with a `FIX` badge added on top to mark the fix release. Artwork credit belongs to the original author; it will be replaced immediately on request.

## Requirements

Only `BepInEx-BepInExPack-5.4.2100`, already declared in `manifest.json`, so mod managers install it automatically.

Without LateCompany: the core features here (orbit-only lobby, hard cut on lever pull, chat notices, invisible-join repair) all work on their own. You only lose LateCompany's extra handling for the invite menu.

## Features

| Feature | What it does |
| --- | --- |
| Orbit-only lobby | Reopens the Steam lobby automatically when the ship returns to orbit |
| In-orbit only | Closes the lobby the moment the lever is pulled or the ship leaves; no joins while landed |
| Hard cut on lever | Closes the lobby, trips the approval gate and disconnects clients that are still mid-handshake; players already in the round are untouched |
| Auto full/space handling | Closes when the lobby is full, reopens when someone leaves and the ship is in orbit |
| Chat notices | "Joining", "someone is joining" and "join rejected", each toggleable |
| Invisible late-join repair | Resets controlled flag, parent, controller, animation parameters and player model — fixes invisible late joiners and missing radar names under MoreCompany |
| Cutscene guard (opt-in, off by default) | Detects the ending/dismissal cutscene, descent and return transitions, or the local player losing control, and keeps the lobby shut until it is over |
| End-of-game stats cleanup | Players who disconnected or quit are removed from the stats list instead of lingering with a "missing" icon |

## Installation

1. Install `BepInExPack` (5.4.2100) through your mod manager.
2. Install this mod.
3. Optional: also install `anormaltwig-LateCompany` 1.0.18 if you want it alongside.
4. Launch the game; the config is created at `BepInEx/config/cn.wesley.orbitlatejoin.cfg`.

Uninstall: remove `BepInEx/plugins/LateJoinFix/`. The config file can stay or be deleted.

## Compatibility

- Target version: **Lethal Company V81**. Other versions are untested; if the patched members are missing, the mod disables itself instead of spamming errors.
- **Only the host needs it.** Clients may install it for the extra notices and the repair in their own view, but a client without it can join normally.
- No version matching is required between host and clients — this mod sends no custom network messages.
- Keep the invisible-join repair enabled when playing with MoreCompany.

## Configuration

All options are grouped; the group names are Chinese because they ship with the Chinese display name.

| Group | Contents |
| --- | --- |
| 01 Master switch | Turns the whole mod on or off |
| 02 Lobby | Auto reopen in orbit, in-orbit-only joining, state poll interval |
| 03 Notices | On-screen notices for opened / closed / someone joined |
| 04 Invisible-join repair | Repair toggle and the timings it runs at (0.5, 1.5, 3, 6 s by default) |
| 05 Debug | Verbose logging |
| 06 Hard cut | Cut toggle, grace window for "still connecting" (12 s default), rejection message |
| 07 Chat notices | Text and toggles for joining / someone joining / rejected |
| 08 Cutscene guard | Force-close during cutscenes and endings (off by default), delay before reopening |
| 09 Stats cleanup | Hide disconnected players from the end-of-game stats list |

## Known limitations

- Chat notices use the vanilla system line, which only keeps 4 lines of history — older notices get pushed out.
- The hard cut relies on a time window to decide who is "still connecting" (12 s by default). A very slow client may be treated as a normal player and survive the cut.
- The invisible-join repair forces the player model to reset; with cosmetic mods you may see a single-frame flicker.
- The cutscene guard is **off by default**: its three detection signals are conservative, and a custom cutscene from another mod could be misread as one, briefly closing the lobby.
- **This is a test build**: host-side logic only, no large-scale regression.

## Source and license

Source: https://github.com/KOS-Yong/LateJoinFix

Code is released under the MIT license. The icon is derived from anormaltwig's original artwork and remains credited to the original author.
