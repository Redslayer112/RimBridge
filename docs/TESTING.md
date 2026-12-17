# Testing

## Unit tests (no game): `scripts/test.sh`
102 tests cover the JSON writer and reader, the markdown renderer, the export folder (atomic writes, change-only writes, stale and game-exit handling, owner-only permissions, symlink refusal), file cleanup, performance statistics, the event buffer, authentication, atomic snapshot swapping, the HTTP server (401, 503, 405, 404, envelope, filters, loopback-only bind, occupied port, stalled clients), robustness (a failing item cannot corrupt a section) grid math, both HTTP transports (every server test runs against `HttpListener` and the built-in TCP server), raw-socket abuse cases for the TCP server, port selection and fallback, demand-driven capture (wake from idle), and regression tests over real data.

MCP server: `cd mcp && npm ci && npm test` runs the MCP test suite against a fake RimBridge server and against real data: configuration discovery (including the runtime port), error mapping, every tool through an in-memory MCP client, resources, prompts and the stdio binary.

### Real-data regression tests
`tests/fixtures/real-1.6.4633/` holds sanitized captures of a live colony (colonist, player-settlement and faction names replaced, free text replaced by placeholders; shapes, numbers and def names unchanged). Both suites read the same files. They check that every section parses and renders, that markdown matches the golden files in `golden/`, that the fields the MCP server reads are present, and that the exporter and server handle the real shapes. MCP tool output is pinned in `mcp/test/golden/real/`. `UPDATE_GOLDEN=1` refreshes golden files after an intended change. New captures: save each endpoint's response as `<section>.json` in a folder and run `scripts/sanitize-fixtures.py <folder> --trade-open <capture with an open trade window>`; the script fails if an original name survives.

## Live test on a throwaway colony
`RIMWORLD_DIR=<game folder> scripts/build.sh --test-hooks && scripts/live-test.sh`

The game starts on an isolated profile: `-savedatafolder` (saves and config) and `XDG_CONFIG_HOME` (Unity preferences) point at a temporary directory. The script refuses to start while any RimWorld process is running and reports whether the real preferences file changed. `RIMBRIDGE_TEST=1` spawns solar, wind, battery, lamps and a rice field and generates sample quests, only on a brand-new colony (tick < 20000). Ctrl-C stops only the process the script started. **Options > Run in background** must be on in the test game; otherwise snapshots go stale while another window has focus.

### Testing against a copy of a save
A save copy is placed in `<scratch>/data/Saves/`. Then:

`RIMBRIDGE_SCRATCH=<scratch> RIMBRIDGE_NO_QUICKTEST=1 RIMBRIDGE_TEST=enrich RIMBRIDGE_AUTOLOAD=<save name> scripts/live-test.sh`

loads the save and adds extra colonists, injuries, mood thoughts, a trader, a small raid and wild animals (some in fogged cells). Further switches: `RIMBRIDGE_SHOTS=<folder>` captures screenshots, `RIMBRIDGE_CLEAN_TEST=1` runs the file deletion, `RIMBRIDGE_W` and `RIMBRIDGE_H` set the window size. All hooks refuse to act unless the save-data folder is the scratch folder.

## Advice quality
The tests prove that the tools print the correct data and that `get_colony_checkup` applies its rules correctly. The scenario checks in `mcp/test/real-data.test.ts` ask player questions with known answers (who is closest to a break, days of food, stuck production, who has no bed, who covers essential work, threats and patients), compute the answer independently from the real capture and compare it with the tool output. How well a language model reasons about that output is not measured.

## Rules
- Live tests never run against the real profile.
- Saves are copied; originals stay untouched.
- Test hooks never ship; a release build contains none. `scripts/build.sh` verifies this with `scripts/check-no-hooks.py`, which searches both string encodings of a .NET assembly (literals are UTF-16, names are ASCII); CI tests the guard itself and `release-verify` runs it on the published zip.

Results: [STATUS.md](STATUS.md).
