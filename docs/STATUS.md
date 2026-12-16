# RimBridge status

Read-only localhost bridge so an LLM or script can read live RimWorld state. Version 0.5.0 (beta).
**RimWorld 1.6: built and tested live. RimWorld 1.7: not built, not tested.**

## Verified live (1.6.4633, Linux native, software rendering)
Tested on a throwaway profile with a copy of a real late-game colony (17 colonists, all five DLCs, 250x250 map):
- Every endpoint returns valid JSON; 401 without token; loopback-only bind; foreign `Host` header rejected; GET only.
- Trade prices match the open trade window (both what you can buy and what you can sell). Alerts match the on-screen alert list. Mood thoughts, message log text, faction relations, world map, quests with reward options, power, farms, rooms.
- Fair mode: hides future events (queued incidents, storyteller points), quest internals, fogged ore/rooms/water/animals; verified in both directions (animals spawned in fog appear only with fair mode off). The toggle and its persistence work.
- Out-of-focus window: the last snapshot is served flagged `stale: true`; with "keep running" ticked the game keeps ticking.
- Markdown export folder (owner-only), per-section capture ticks, `/perf`.

## Performance (17 colonists; software-rendered, so the game itself is slow)
Capture is time-sliced to 3 ms per frame: whole bridge cost per frame avg 0.2 ms, p95 3 ms, max 5 ms. A full cycle takes about 270 ms wall time (~20 ms CPU). The export runs on its own thread (~2 ms), HTTP requests take 1-9 ms.
Not measured: 30+ colonists, multi-year saves, Windows.

## MCP server (`mcp/`)
12 read-only tools, 22 resources, 5 prompts. 30 tests against a fake bridge plus a live end-to-end run against the real game (discovery of token and port, all tools, resources, prompts, no token in any output). CI runs the tests on Linux and Windows with Node 20/22/24 (the Windows and Node 20/22 combinations have not been run yet).

## Not verified / not done
- RimWorld 1.7 (Waylith engine, net10.0): whether the 1.6 DLL loads is unknown; plan is shared source, two builds.
- Windows and macOS (only Linux/Mono tested). `HttpListener` can behave differently on Windows; a small `TcpListener` fallback is an option.
- Anomaly invisibility (`IsHiddenFromPlayer`) and a real queued incident were not exercised.
- Mods beyond the five DLCs; caravans in motion; multiple home maps.
- The export folder cleanup on game exit is best effort (see README).

## Known limits
- `/world_map` lists only the 60 nearest settlements (the total count is reported).
- Detailed sections describe the home map; no per-map detail or `?map=` selector.
- Growth map assumes daylight and uses the crop's fertility factor only; wild grass counts as clearable, trees block.
- Trade offers exist only while a trade window is open (that is when the player can see them).
- Quests: only offered and active quests exist (the game generates quests when offered).

## Ideas
MCP wrapper (get_state, compare_quest_options, growth_advice), timeline logger (state to JSONL for training data), `/changes?since`, SSE push, Harmony event hooks (raid start, death), colonist schedules and bills, more DLC depth (genes, mechs, precepts, anomaly, permits), faction goodwill history and settlement counts, `?map=` selector, 1.7 build, TcpListener fallback.

## Maintainer notes
- Tests: `scripts/test.sh` (no game needed). Live test: `RIMWORLD_DIR=... scripts/build.sh --test-hooks && scripts/live-test.sh` (isolated profile, never touches real saves). Test hooks must never ship; `scripts/build.sh` without the flag fails if the DLL contains them.
- `reference/` holds decompiled game code for reading real APIs (`scripts/decompile.sh`); it is copyrighted, gitignored and must never be committed.
