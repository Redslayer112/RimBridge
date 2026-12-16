# Testing

## Unit tests (no game): `scripts/test.sh`
63 tests cover the JSON writer and reader, the markdown renderer, the export folder (atomic writes, change-only writes, stale and game-exit handling, owner-only permissions, symlink refusal), file cleanup, performance statistics, the event buffer, authentication, atomic snapshot swapping, the HTTP server (401, 503, 405, 404, envelope, filters, loopback-only bind, occupied port, stalled clients), robustness (a failing item cannot corrupt a section) and grid math.

MCP server: `cd mcp && npm ci && npm test` runs 30 tests against a fake RimBridge server: configuration discovery, error mapping, every tool through an in-memory MCP client, resources, prompts and the stdio binary.

## Live test on a throwaway colony
`RIMWORLD_DIR=<game folder> scripts/build.sh --test-hooks && scripts/live-test.sh`

The game starts on an isolated profile: `-savedatafolder` (saves and config) and `XDG_CONFIG_HOME` (Unity preferences) point at a temporary directory. The script refuses to start while any RimWorld process is running and reports whether the real preferences file changed. `RIMBRIDGE_TEST=1` spawns solar, wind, battery, lamps and a rice field and generates sample quests, only on a brand-new colony (tick < 20000). Ctrl-C stops only the process the script started. **Options > Run in background** must be on in the test game; otherwise snapshots go stale while another window has focus.

### Testing against a copy of a save
A save copy is placed in `<scratch>/data/Saves/`. Then:

`RIMBRIDGE_SCRATCH=<scratch> RIMBRIDGE_NO_QUICKTEST=1 RIMBRIDGE_TEST=enrich RIMBRIDGE_AUTOLOAD=<save name> scripts/live-test.sh`

loads the save and adds extra colonists, injuries, mood thoughts, a trader, a small raid and wild animals (some in fogged cells). Further switches: `RIMBRIDGE_SHOTS=<folder>` captures screenshots, `RIMBRIDGE_CLEAN_TEST=1` runs the file deletion, `RIMBRIDGE_W` and `RIMBRIDGE_H` set the window size. All hooks refuse to act unless the save-data folder is the scratch folder.

## Rules
- Live tests never run against the real profile.
- Saves are copied; originals stay untouched.
- Test hooks never ship; a release build contains none (`scripts/build.sh` verifies).

Results: [STATUS.md](STATUS.md).
