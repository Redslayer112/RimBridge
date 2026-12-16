# Changelog

## 0.5.0 (beta): first public release
This is the first published version (earlier internal builds were numbered 0.1.0). Verified on RimWorld 1.6.4633 on Linux; Windows and macOS are covered by CI for the game-independent parts only.

**The mod**
- Read-only localhost bridge for RimWorld 1.6: colonists (mood thoughts, skills, health with permanent/needs-treatment flags), quests with reward options, power, farms, growth map, rooms, factions, world map (nearest settlements plus a per-faction summary of all of them), alerts, message log, trade offers while a trade window is open, multi-map overview.
- Fair mode on by default (only what the player can see; no future events); only the player can turn it off in Mod settings.
- Markdown snapshot files for local AI tools, `?format=md`, `/perf` timing stats, time-sliced capture (no frame hitches), owner-only token and export folder, stale snapshots served flagged instead of an error.

**The MCP server (`mcp/`)**
- 12 read-only tools, every section as a resource, 5 guided prompts; finds the token and port automatically; sends the token only to loopback; verified end to end against the live game.

**Docs:** the README is now a short player guide; technical details moved to `docs/DEVELOPERS.md`.

**Video:** a 30-second plain-language intro video built on real in-game footage (`docs/media`), linked from the README.

**Install**
- Player zip `RimBridge-0.5.0.zip` (no build needed) and `rimbridge-mcp-0.5.0.tgz`, both with SHA-256 checksums, attached to the GitHub Release.

**Known limits:** see the README. Not yet tested: RimWorld 1.7, Windows and macOS in-game, 30+ colonists, Anomaly invisible entities.
