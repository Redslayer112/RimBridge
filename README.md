# RimBridge

Read-only localhost JSON bridge for RimWorld. Local tools (curl, scripts, an LLM via MCP) can read live colony state:
colonists, offered/active quests with reward options, power, farms, growth map, rooms, factions, tile resources.

Status: **RimWorld 1.6 built and tested live. 1.7 not built yet.** See `docs/STATUS.md` for results, issues and next steps.
Binds `127.0.0.1` only, bearer-token protected, never writes to the game, fair mode on by default.

## Install (1.6)
Run `RIMWORLD_DIR=<game folder> scripts/build.sh` (needs the .NET SDK and your RimWorld install), copy `mod/RimBridge` into the game's `Mods/` folder, enable "RimBridge". No Harmony needed.
Token: `<save data>/Config/RimBridge/token.txt` (created on first run). Port: 8765 (`port.txt` beside the token, or env `RIMBRIDGE_PORT`).

## Turn on Options > Run in background
Unity pauses the game loop when the window is unfocused. The bridge then serves the last snapshot flagged `stale: true` (the game is frozen, so it is still accurate). To keep it live, enable Options > Run in background, or tick "Keep the game running while unfocused" in Mod settings > RimBridge.

## Fair mode
On by default: only what you can see in the game is reported (unfogged map, world map, offered quests); never future events or hidden things. Only the player can switch it off (Options > Mod settings > RimBridge), with a warning.

## Use
```
curl -H "Authorization: Bearer $(cat token.txt)" http://127.0.0.1:8765/all-info
```
Endpoints and fields: `docs/API.md`.

## Snapshot files (easiest for local AI tools)
While a game is running, RimBridge mirrors the latest state into a private folder, one markdown file per topic: `health.md` (start here: status, stale flag, file list), `colonists.md`, `quests.md`, `trade.md`, `alerts.md`, ... Files are rewritten only when their content changes, and removed when you turn the setting off or (best effort) when the game exits; a crash can leave them behind, and they are cleared on the next start.
Folder: `$XDG_RUNTIME_DIR/rimbridge` on Linux (else `<temp>/rimbridge-<user>`); override with env `RIMBRIDGE_EXPORT_DIR` or `export_dir.txt` beside the token. It is owner-only (mode 700) and a symlinked folder is refused. `$XDG_RUNTIME_DIR` is cleared at logout. Turn it off in Mod settings > RimBridge. The same data is available over HTTP as markdown with `?format=md`, and timing stats at `/perf`.

## Known limits
- **Settlements:** `/world_map` lists the 60 nearest settlements of other factions (the game can have 250+). Farther ones are not listed; `settlements_total` shows the full count.
- **Maps:** detailed sections describe the home map. `/maps` lists every loaded map, but there is no per-map detail or `?map=` selector yet (it would need one snapshot per map).
- **Trade:** offers exist only while a trade window is open (that is when the player can see them).
- **Growth map** assumes daylight and uses the crop's fertility factor only.
- Tested on RimWorld 1.6.4633 (Linux). Not yet tested: 1.7, Windows, macOS, mods beyond the DLCs.

## Security
Loopback only, bearer token required, GET only. The token file and the export folder are owner-only on Linux/macOS. A request with a foreign `Host` header is rejected. Anything holding your token can read your colony state, so do not share it.

## Layout
- `src/RimBridge.Core` pure library (JSON, auth, server, snapshot store, grid math), builds for net472 and net10.0, no game references
- `src/RimBridge` the mod (reads game state on the main thread). Needs the game's assemblies (`-p:GameManaged=<.../Managed>` to override the path)
- `tests/RimBridge.Tests` unit tests; `scripts/` build, test, live-test, decompile; `docs/` API, testing, plan, status
- `mod/RimBridge` the distributable mod folder (About.xml + staged DLLs, DLLs are not committed)

## Scripts
`scripts/build.sh [--test-hooks]`, `scripts/test.sh`, `scripts/live-test.sh` (throwaway colony, isolated profile), `scripts/decompile.sh` (reference/, gitignored).
Never ship a build made with `--test-hooks`. Never run the game against your real profile for tests.
