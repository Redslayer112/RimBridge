# RimBridge status

Version 0.8.1 (beta). Read-only localhost bridge between a running RimWorld game and AI agents.
RimWorld 1.6: built and tested live. RimWorld 1.7 (current stable since 2026-12-04, Waylith engine): not tested; the wiki states that 1.6 mods should load unchanged through the compatibility shim.

## Verified (RimWorld 1.6.4633, Linux native, software rendering)
Tested on a throwaway profile with a copy of a late-game colony (17 colonists, all five DLCs, 250x250 map):
- Every endpoint returns valid JSON. Requests without a token return 401. The server binds loopback only. A foreign `Host` header is rejected. Only GET is accepted.
- Trade prices match the open trade window (items to buy and items to sell). Alerts match the on-screen alert list. Mood thoughts, message log text, faction relations, world map, quests with reward options, power, farms and rooms are reported.
- Fair mode hides future events (queued incidents, storyteller points), quest internals and fogged ore, rooms, water and animals. Verified in both directions: animals spawned in fog appear only with fair mode off. The toggle and its persistence work.
- A window without focus keeps the last snapshot served with `stale: true`. With the keep-running setting enabled, the game keeps ticking.
- The markdown export folder is owner-only. Per-section capture ticks and `/perf` are reported.
- The built-in TCP server, port auto-pick (`active_port.txt`) and demand-driven capture were verified in the game under Mono: configured port occupied, port 18766 taken, `rimbridge-mcp --check` found it without configuration, and the first request after 75 seconds of idle waited 0.5 s and received a fresh snapshot.
- The Work tab export matches the game's Work tab for the colonists compared (priorities and blank cells). The Schedule export follows the game's per-hour timetable.
- Assignments, bills, animal training and research were captured from the running game (17 colonists, 9 workbenches with 23 bills, 80 animals). The policy counts add up to the colonist count; the output was not compared line by line with the in-game Assign tab or bill windows.
- Rooms and beds, game conditions, Biotech/Ideology/Royalty data, defense, storage, backlogs and spoilage were captured from the running game (25 rooms, 27 beds for people, colonists with genes; all three DLCs active). Rooms and logistics are time-sliced; in steady state the whole bridge costs 0.18 ms per frame on average (maximum 4.5 ms). The game has no weather forecast and none is reported. The capture had no mechanitor and no filled ideology role, so those parts are covered only by the fake-data tests. Quality stats and counts were not compared line by line with the in-game screens.
- Colonists, slaves and prisoners were captured from the running game (17 colonists, 1 slave created by the test hooks, 2 prisoners). The work a slave cannot do in the data (Warden, Hunting, Art, Research) matches the wiki; `population` counts free colonists only and the food estimate counts everybody who eats (colonists, slaves and prisoners).
- **Delete all RimBridge files** (settings button with confirmation dialog) removes the snapshot files, token, port and folder files, stops the HTTP server and persists the export setting as off. Verified in the game, including the dialog and the status message.

## Performance (17 colonists, software-rendered game)
Capture is time-sliced to 3 ms per frame. Whole bridge cost per frame: 0.2 ms average, 3 ms 95th percentile, 5 ms maximum. A full cycle takes about 270 ms wall time and ~20 ms CPU. The export runs on its own thread (~2 ms); HTTP requests take 1 to 9 ms.
Not measured: 30+ colonists, multi-year saves, Windows.

## MCP server (`mcp/`)
14 read-only tools, no resources or prompts. 103 tests run against a fake bridge and against sanitized real data. A live end-to-end run against the game covered discovery of token and port (including a game that moved to another port), all tools and the absence of the token in any output. CI runs the tests on Linux and Windows with Node 20, 22 and 24. The published v0.8.0 package was installed from the release asset and run against the live game on a copy of a late-game save: 23 tool calls covering every tool and view, with no errors, unresolved values or token in any output. The build is byte-reproducible: rebuilding the tagged source gives the published DLLs.

## Not verified
- RimWorld 1.7 (Waylith engine, net10.0): whether the 1.6 DLL loads and works is unknown; nothing here ran on 1.7. If it does not load unchanged, the approach is shared source and a second build into `1.7/Assemblies`.
- Windows and macOS in-game (only Linux/Mono tested; a platform test form and `rimbridge-mcp --report` collect results). `HttpListener` can behave differently on Windows; a `TcpListener` fallback is the intended remedy.
- Anomaly invisibility (`IsHiddenFromPlayer`) and a real queued incident.
- Mods beyond the five DLCs, caravans in motion, multiple home maps.
- Export folder cleanup on game exit is best effort.
- Claude Code, Codex and other harness connections: verified with the official MCP test client; not yet run in the agents themselves.
- `rimbridge-mcp init` was run against the published release in a temporary folder (download, checksum, extraction identical to the zip) and is exercised by tests with fake agents; registration with the real Claude Code and Codex was not run. After each release the `release-verify` workflow installs the published assets on Linux and Windows.
- The agent install guide (`docs/AGENT_INSTALL.md`) was not followed end to end by an agent.

## Known limits
- `/world_map` lists the 60 nearest settlements; totals and a per-faction summary cover all of them.
- Detailed sections describe the home map; per-map detail and a `?map=` selector are not implemented.
- The growth map assumes daylight and uses the crop's fertility factor only; wild grass counts as clearable, trees block.
- Trade offers exist only while a trade window is open.
- Only offered and active quests exist; the game generates quests when it offers them.

## Not implemented
Timeline logger (state to JSONL), `/changes?since`, push events, Harmony event hooks (raid start, death), the details inside policies (apparel filters, drug entries, food restrictions), the research queue, DLC depth (genes, mechs, precepts, anomaly, permits), faction goodwill history, `?map=` selector, a 1.7 build.

## Maintenance
- Tests: `scripts/test.sh` (no game). Live test: `RIMWORLD_DIR=... scripts/build.sh --test-hooks && scripts/live-test.sh` (isolated profile). A release build contains no test hooks; `scripts/build.sh` fails if it does.
- `reference/` holds decompiled game code for reading real APIs (`scripts/decompile.sh`). It is copyrighted, git-ignored and never committed.
