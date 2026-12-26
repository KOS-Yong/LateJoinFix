# 0.0.2

- The lobby now closes the moment the lever is pulled, not when the descent actually starts. Vanilla calls `StartGame` about a second after the lever animation, and the ship still counts as "in orbit" until then; a join landing in that window used to be let in and hung on the atmosphere loading screen. Any join attempt during that window is now rejected with the usual reason, and the lobby cannot reopen until the departure is done or the pull is cancelled.
- A player who dropped and rejoined keeps their name on the end game report. A row is now removed only when no client holds its slot any more; the vanilla "disconnected mid-game" flag is never reset after a rejoin, so keying off it alone blanked the row of a returning player.
- New `Hide departed players in the spectate list` switch (on by default): the avatar rows at the bottom left (vanilla spectate list) no longer keep the row of a player who left. It is rebuilt on disconnect, right before the end game stats are filled, and once a second while a departed row is still showing.
- "In orbit" now really means idle orbit: the descent (`travellingToNewLevel`) and level loading count as out of orbit, so joining is closed and the "late joining is available" notice no longer appears while the ship is entering the atmosphere.
- Lever pull no longer disconnects players who already joined: the "still joining" test now uses Netcode's spawned `PlayerObject`, approval entries are dropped once a player is in, and anything older than the handshake window is never cut.
- New `Hide disconnected players in the player list` switch (on by default) clears the bottom-left player list row of a player who left, including someone who quit before the round started. It runs on disconnect and as a one-second sweep on the host.
- New `Mute voice slot log spam` switch (on by default) drops the repeated vanilla `Unable to connect player to voice ...` and `Skipping player #... as they are not controlled or dead` lines. Only those two kinds of lines are filtered.
- The lobby opens again once the ship is back in orbit, so the Steam "invite to game" entry is back for the rest of the run. Keeping it closed after one lever pull is now an opt-in switch (`Stay closed after lever pull`, off by default).
- Lever pull now only closes the lobby and rejects new connections by default. Disconnecting clients that were approved seconds ago is a separate `Drop in-flight joins on lever pull` switch, off by default, so a player who just got in is no longer kicked at the lever.
- End game stats cleanup now matches by player slot (a slot no client holds any more counts as gone) plus a Netcode connection check on the host, so a player who quit mid-game is really removed, name and icon both. A player whose client id was reset on disconnect can no longer be mistaken for the host.
- End game stats cleanup now also drops rows whose client is no longer connected, not just the `disconnectedMidGame` flag, so a player who left can no longer stay on the report.
- New `Notice color` option (`#FFFF00` by default): chat notices are now yellow instead of the vanilla purple system color; leave it empty for the old look.
- New `Stay closed after lever pull` option (on by default): once the lever has been pulled, the lobby is no longer reopened for the rest of that run, so late joiners cannot get stuck on a black loading screen after a descent. Hosting a new game resets it.
- New `Language` option (`en` / `cn`): screen notices, chat notices and the rejection reason are shown in the selected language; log lines stay English.
- Notice and chat text fields are now optional overrides: empty means the built-in text of the selected language.
- Config page is now fully English: section names, option names, descriptions and the default notice / chat texts.
- Log lines and the plugin display name are now English too; log entries are tagged `[LateJoinFix]`.
- Option names changed, so an existing `cn.wesley.orbitlatejoin.cfg` is regenerated with English names and defaults; delete the old file if you want a clean one.
- Behaviour is unchanged otherwise.

# 0.0.1

- First release (test build).
- Reopens the Steam lobby automatically when the ship returns to orbit; joining is allowed only in orbit.
- Closes the lobby and hard-rejects new connections the instant the lever is pulled or the ship leaves, and disconnects clients still mid-handshake.
- Closes automatically when full, reopens when a player leaves.
- Chat notices: local joining, someone joining, local join rejected.
- Invisible late-join repair: resets controlled flag, parent, controller, animation parameters and player model.
- Cutscene guard (off by default): forces the lobby shut during the ending/dismissal cutscene, descent and return transitions, and while the local player loses control; reopens after a configurable delay.
- End-of-game stats cleanup: players who disconnected or quit are removed from the stats list instead of showing a name with a "missing" icon.
