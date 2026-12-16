# Changelog

## Unreleased
- `mcp/`: MCP server (TypeScript) with 12 read-only tools, resources for every section and 5 prompts; finds the token and port automatically; 30 tests; verified end to end against the live game.
- Colonist injuries now report `permanent` and `needs_treatment`; `/world_map` adds `settlements_by_faction` (all settlements, not just the nearest 60).
- Player-facing release zip (`scripts/release.sh`) and a no-build install guide.

## 0.1.0
First version. Read-only localhost bridge for RimWorld 1.6: colonists (mood thoughts, skills, health), quests with reward options, power, farms, growth map, rooms, factions, world map, alerts, message log, trade offers while a trade window is open, multi-map overview.
Fair mode on by default (only what the player can see; no future events); only the player can turn it off in Mod settings.
Markdown snapshot files for local AI tools, `?format=md`, `/perf` timing stats, time-sliced capture (no frame hitches), owner-only token and export folder.
