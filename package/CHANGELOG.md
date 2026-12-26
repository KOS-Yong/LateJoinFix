# 0.0.2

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
