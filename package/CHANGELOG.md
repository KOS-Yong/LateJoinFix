# 0.0.3

- Documentation only, no behaviour change: the store page and changelog are now short summaries instead of long tables and item-by-item lists.

# 0.0.2

- The lobby closes the instant the lever is pulled instead of when the descent starts, and joins attempted in that window are rejected, so late joiners no longer hang on the atmosphere loading screen.
- Leaving players are cleaned up everywhere: the end game report, the in-game player list and the avatar rows at the bottom left. A player who dropped and rejoined keeps their name on the report.
- Joining is closed while the ship is descending or loading, and the "late joining is available" notice no longer appears there; back in orbit the lobby reopens so the Steam invite entry works again.
- Text language option (`en` / `cn`), yellow chat notices with a configurable colour, and the repeated vanilla voice-slot log lines are muted by default.
- Config page, log lines and plugin display name are English; existing configs are regenerated with the new option names.

# 0.0.1

- First release (test build): orbit-only late joining, lobby reopened on return to orbit, lobby closed and new connections rejected when the lever is pulled or the ship leaves.
- Chat notices, invisible late-join repair, and automatic close when the lobby is full.
