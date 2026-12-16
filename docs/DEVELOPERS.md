# RimBridge for developers and advanced users

Player-facing guide: the [README](../README.md). This page keeps the technical details.

[![tests](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml/badge.svg)](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml)

## Other ways to connect an AI tool
RimBridge exposes the same live data three ways. The README covers the MCP route (Claude Desktop / Claude Code); the others are for scripts and other tools.

- **MCP server** (`mcp/`): 12 read-only tools, resources and prompts. See [mcp/README.md](../mcp/README.md).
- **Snapshot files:** while a game runs, RimBridge mirrors the latest state into a private folder, one markdown file per topic: `health.md` (start here: status, stale flag, file list), `colonists.md`, `quests.md`, `trade.md`, `alerts.md`, ... Files are rewritten only when their content changes and removed when you turn the setting off or (best effort) when the game exits; a crash can leave them behind, and they are cleared on the next start. Folder: `$XDG_RUNTIME_DIR/rimbridge` on Linux (else `<temp>/rimbridge-<user>`); override with env `RIMBRIDGE_EXPORT_DIR` or `export_dir.txt` beside the token. It is owner-only (mode 700) and a symlinked folder is refused. `$XDG_RUNTIME_DIR` is cleared at logout. The exact folder is shown in Options > Mod settings > RimBridge.
- **HTTP API:** `curl -H "Authorization: Bearer <token>" "http://127.0.0.1:8765/colonists?format=md"`. The token is in `<save data>/Config/RimBridge/token.txt`; port 8765 (change with `port.txt` beside it or env `RIMBRIDGE_PORT`). Add `?format=md` to any section for compact markdown; `/perf` shows timing stats. Full reference: [API.md](API.md).

## What it reports
22 data sections: `colony`, `world`, `colonists`, `threats`, `resources`, `power`, `farms`, `infrastructure`, `animals`, `map`, `environment`, `tile`, `growth`, `access`, `maps`, `world_map`, `alerts`, `message_log`, `trade`, `quests`, `incidents`, `events`; plus `/health`, `/perf`, `/all-info`. Full field list: [API.md](API.md).

## Turn on "Run in background" (recommended)
Unity pauses the whole game loop when the window loses focus. The bridge then serves the last snapshot flagged `stale: true` (the game is frozen, so it is still accurate). To keep it live while you work in another window, enable **Options > Run in background**, or tick **Keep the game running while unfocused** in Mod settings > RimBridge.

## Fair mode
On by default: only what you can see in the game is reported (unfogged map cells, the world map, offered quests, open trade windows). Never future events (queued incidents, storyteller points), quest internals, or fogged and hidden things. Only the player can switch it off (Options > Mod settings > RimBridge), with a warning; no request can override it. With it off, the bridge also exposes hidden information, which can spoil the game.

## How it works
```
 game thread (time-sliced, 3 ms/frame)        background threads
 ┌──────────────────────────────┐   atomic    ┌─────────────────────────┐
 │ collectors read game state   │──snapshot──▶│ HTTP server (loopback)  │ JSON / ?format=md
 │ one section / colonist / 1k  │   swap      │ markdown exporter       │──▶ health.md, colonists.md, ...
 │ cells per step, fair-mode    │             └─────────────────────────┘
 │ filtered at the source       │      immutable snapshots: readers never touch game objects
 └──────────────────────────────┘
```

## Stats
| | |
|---|---|
| Code | ~3,000 lines of C# (Core library 1,226, mod 1,807) + ~1,100 lines of TypeScript (MCP), with ~1,500 lines of tests |
| Tests | 60 unit tests for the mod's core (Linux, Windows, macOS in CI) + 30 for the MCP server (Linux, Windows; Node 20/22/24); none need the game |
| Data | 22 sections, about 78 KB as markdown for a 17-colonist colony |
| Bridge cost | per frame: 0.2 ms average, 3 ms 95th percentile, 5 ms max (17 colonists, 250x250 map); a full capture cycle takes about 270 ms and ~20 ms of CPU |
| Verified live | RimWorld 1.6.4633 on Linux (see [STATUS.md](STATUS.md)) |

Live numbers for your own game: `/perf`.

## Known limits
- **Settlements:** `/world_map` lists the 60 nearest settlements of other factions (the game can have 250+); `settlements_total` shows the full count.
- **Maps:** detailed sections describe the home map. `/maps` lists every loaded map, but there is no per-map detail or `?map=` selector yet.
- **Trade:** offers exist only while a trade window is open, which is when the player can see them.
- **Growth map** assumes daylight and uses the crop's fertility factor only.
- Tested on RimWorld 1.6 / Linux only. Windows, macOS, Proton and 1.7 are analysed in [COMPATIBILITY.md](COMPATIBILITY.md) but not tested.

## Security
Loopback only, bearer token required, GET only. The token file and export folder are owner-only on Linux/macOS, a foreign `Host` header is rejected, and web pages cannot call it. Anything holding your token can read your colony state, so do not share it. See [SECURITY.md](../SECURITY.md).

## Development
- Build from source (needs the .NET SDK and your RimWorld install): `RIMWORLD_DIR=<game folder> scripts/build.sh`; the player zip comes from `scripts/release.sh`.
- Unit tests, no game needed: `scripts/test.sh`
- Throwaway-colony live test on an isolated profile: [TESTING.md](TESTING.md)
- Contributing rules (read-only, fair mode, no game files): [CONTRIBUTING.md](../CONTRIBUTING.md)
- Layout: `mcp/` (MCP server, TypeScript), `src/RimBridge.Core` (JSON, server, snapshots, exporter; no game references; net472 + net10.0), `src/RimBridge` (the mod; reads the game on the main thread), `tests/`, `scripts/`, ``, `mod/RimBridge` (About.xml; built DLLs are staged here but not committed).
- Version history: [CHANGELOG.md](../CHANGELOG.md). Status and ideas: [STATUS.md](STATUS.md).

## Links
[CHANGELOG](../CHANGELOG.md) | [Status and ideas](STATUS.md) | [Compatibility](COMPATIBILITY.md) | [Testing](TESTING.md) | [Legal notes](LEGAL.md) | [Contributing](../CONTRIBUTING.md) | [Security policy](../SECURITY.md)
