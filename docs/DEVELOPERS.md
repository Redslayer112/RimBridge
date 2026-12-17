# RimBridge technical documentation

Player guide: [README](../README.md).

[![tests](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml/badge.svg)](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml)

## Interfaces
RimBridge exposes the live game state through three interfaces.

- **MCP server (`mcp/`).** 22 read-only tools (no prompts: a client can ask any question), one resource per data section and one per reference topic. Reference: [mcp/README.md](../mcp/README.md).
- **Snapshot files.** While a game runs, the latest state is mirrored into a private folder, one markdown file per topic: `health.md` (status, stale flag, file list), `colonists.md`, `quests.md`, `trade.md`, `alerts.md` and others. Files are rewritten only when their content changes. They are removed when the setting is switched off, when the game exits (best effort) or through **Delete all RimBridge files** in the mod settings. A crash can leave files behind; the next start removes them. Default folder: `$XDG_RUNTIME_DIR/rimbridge` on Linux, otherwise `<temp>/rimbridge-<user>`. Override: environment variable `RIMBRIDGE_EXPORT_DIR` or `export_dir.txt` next to the token. The folder is owner-only (mode 700) and a symlinked folder is refused. `$XDG_RUNTIME_DIR` is cleared at logout. The exact folder is shown in **Options > Mod settings > RimBridge**.
- **HTTP API.** `curl -H "Authorization: Bearer <token>" "http://127.0.0.1:8765/colonists?format=md"`. The token is in `<save data>/Config/RimBridge/token.txt`. The default port is 8765 (`port.txt` next to the token or environment variable `RIMBRIDGE_PORT`). `?format=md` returns compact markdown for any section; `/perf` returns timing statistics. Reference: [API.md](API.md).

## Server, ports and resource use
- **Transports.** The server runs on `HttpListener` and falls back to a built-in HTTP/1.1 server on a loopback `TcpListener` when `HttpListener` cannot start (for example a missing URL reservation on Windows). `RIMBRIDGE_SERVER=tcp|httplistener|auto` forces a choice; `/health` reports the active `backend`. Both transports share one request handler. The TCP transport accepts GET only, rejects request bodies and absolute-form targets, caps the request head at 8 KB, enforces a read deadline, closes each connection after one response and validates the `Host` header (DNS-rebinding guard).
- **Port selection.** The configured port (`port.txt` or `RIMBRIDGE_PORT`, default 8765) is tried first; when it is in use, the next 9 ports are tried. The port in use is written to `active_port.txt` (runtime state, removed at exit) and reported by `/health`. The MCP server reads it before `port.txt`.
- **Threads.** Game objects are read on the game thread only, because Unity and RimWorld are not thread-safe; that part is time-sliced to at most 3 ms per frame. HTTP serving, markdown rendering and file export run on background threads.
- **Demand-driven capture.** Capture runs every second, every 3 seconds while the game is paused (unless a trade window is open), and stops after 60 seconds without any request when snapshot files are off (snapshot files count as demand). A request after an idle period wakes capture and waits up to 2 seconds for a fresh snapshot, so stale data is never served for that reason. `/health` reports `capture_mode` (`live`, `paused`, `idle`).

## Data sections
22 sections: `colony`, `world`, `colonists`, `threats`, `resources`, `power`, `farms`, `infrastructure`, `animals`, `map`, `environment`, `tile`, `growth`, `access`, `maps`, `world_map`, `alerts`, `message_log`, `trade`, `quests`, `incidents`, `events`. Additional endpoints: `/health`, `/perf`, `/snapshot`.

## Focus loss
Unity pauses the game loop when the window loses focus. While paused, the last snapshot is served with `stale: true`; the paused game state is unchanged, so the snapshot stays accurate. **Options > Run in background**, or **Keep the game running while unfocused** in the mod settings, keeps the data live. The mod setting changes Unity's flag for the session only and never writes the game preferences.

## Fair mode
Fair mode is on by default. Only what the player can see in the game is reported: unfogged map cells, the world map, offered quests and open trade windows. Future events (queued incidents, storyteller points), quest internals and fogged or hidden information are excluded. Only the player can switch fair mode off (**Options > Mod settings > RimBridge**, with a warning). No request parameter overrides it. Turning fair mode on clears the served snapshot immediately.

## Architecture
```
 game thread (time-sliced, 3 ms/frame)        background threads
 ┌──────────────────────────────┐   atomic    ┌─────────────────────────┐
 │ collectors read game state   │──snapshot──▶│ HTTP server (loopback)  │ JSON / ?format=md
 │ one section / colonist / 1k  │   swap      │ markdown exporter       │──▶ health.md, colonists.md, ...
 │ cells per step, fair-mode    │             └─────────────────────────┘
 │ filtered at the source       │      immutable snapshots: readers never touch game objects
 └──────────────────────────────┘
```
Readers see only complete, immutable snapshots. Each item is serialized in isolation, so one failing item cannot corrupt a section.

## Statistics
| | |
|---|---|
| Code | ~3,000 lines of C# (Core library 1,226, mod 1,807) and ~1,100 lines of TypeScript (MCP), ~1,500 lines of tests |
| Tests | 102 unit and regression tests for the core library (Linux, Windows, macOS in CI) and 38 for the MCP server (Linux, Windows; Node 20, 22, 24), including regression tests over real captured data. None requires the game. |
| Data | 22 sections, about 78 KB as markdown for a 17-colonist colony |
| Bridge cost | Per frame: 0.2 ms average, 3 ms 95th percentile, 5 ms maximum (17 colonists, 250x250 map). A full capture cycle takes about 270 ms wall time and ~20 ms CPU. |
| Verified live | RimWorld 1.6.4633 on Linux ([STATUS.md](STATUS.md)) |

Live numbers: `/perf`.

## Known limits
- `/world_map` lists the 60 nearest settlements of other factions; `settlements_total` and `settlements_by_faction` cover all of them.
- Detailed sections describe the home map. `/maps` lists every loaded map; per-map detail and a `?map=` selector are not implemented.
- Trade offers exist only while a trade window is open, which is when the player sees them.
- The growth map assumes daylight and uses the crop's fertility factor only.
- Tested on RimWorld 1.6 and Linux only. Windows, macOS, Proton and 1.7 are analysed in [COMPATIBILITY.md](COMPATIBILITY.md) and not tested.

## Security
Loopback only, bearer token required, GET only. The token file and the export folder are owner-only on Linux and macOS. A foreign `Host` header is rejected. Web pages cannot call the API. Anything holding the token can read the colony state. Policy: [SECURITY.md](../SECURITY.md).

## Development
- Build from source (.NET SDK and a RimWorld installation required): `RIMWORLD_DIR=<game folder> scripts/build.sh`. The player zip comes from `scripts/release.sh`.
- Release: bump the version in `About.xml`, `BridgeServer.ModVersion`, `mcp/package.json` (and lock) and `mcp/src/server.ts`, add a `## <version>` section to `CHANGELOG.md`, commit and push. `scripts/check-versions.py` (also run by CI) verifies that all agree. `scripts/publish.sh [--dry-run]` then checks a clean, pushed commit with green CI, builds the assets (`scripts/release.sh`, which refuses a DLL containing test hooks through `scripts/check-no-hooks.py`) and creates the GitHub release with notes taken from the changelog and attaches `docs/AGENT_INSTALL.md` (with a SHA-256 file) so the hands-off install link points at an immutable file. The `release-verify` workflow re-checks the published assets (checksums, archive layout, no test hooks, installation with `rimbridge-mcp init --install-mod` on Linux and Windows). The DLL cannot be built in CI because it references the game's assemblies.
- Unit tests, no game required: `scripts/test.sh`.
- Live test on an isolated throwaway profile: [TESTING.md](TESTING.md).
- Contribution rules: [CONTRIBUTING.md](../CONTRIBUTING.md).
- Layout: `mcp/` (MCP server, TypeScript), `src/RimBridge.Core` (JSON, server, snapshots, exporter; no game references; net472 and net10.0), `src/RimBridge` (the mod; reads the game on the main thread), `tests/`, `scripts/`, `docs/`, `mod/RimBridge` (About.xml; built DLLs are staged here and not committed).

## Links
[CHANGELOG](../CHANGELOG.md) | [Status](STATUS.md) | [Compatibility](COMPATIBILITY.md) | [Testing](TESTING.md) | [Legal](LEGAL.md) | [Contributing](../CONTRIBUTING.md) | [Security policy](../SECURITY.md)
