# Testing

## Unit tests (no game): `scripts/test.sh`
60 tests: JSON writer, mini JSON reader, markdown renderer, export folder (atomic writes, only-on-change, stale/leaving-game handling, owner-only permissions, symlink refusal), perf stats, token permissions, robustness (a failing item cannot corrupt a section; a stalled client cannot block the server), (escaping, culture, nesting), event ring buffer (overflow, concurrency), auth, atomic snapshot swap,
HTTP server (401/503/405/404, envelope, filters, loopback-only bind, occupied port), grid math (encoding, blocks, regions, water bodies).

## Live test on a throwaway colony: `RIMWORLD_DIR=<game folder> scripts/build.sh --test-hooks && scripts/live-test.sh`
Isolated profile: `-savedatafolder` (saves/config) + `XDG_CONFIG_HOME` (Unity prefs) point at a temp dir. Refuses to start if any RimWorld
process is already running. Prints whether the real prefs file changed. RIMBRIDGE_TEST=1 spawns solar/wind/battery/lamps and a rice field, and
generates sample quests, only on a brand-new colony (tick < 20000). Stop with Ctrl-C (kills only the process the script started).
Turn on Options > Run in background in the test game or snapshots go stale when you look at another window.

### Testing against a copy of a save
Copy a save into `<scratch>/data/Saves/` yourself (never test against the real profile). Then
`RIMBRIDGE_SCRATCH=<scratch> RIMBRIDGE_NO_QUICKTEST=1 RIMBRIDGE_TEST=enrich RIMBRIDGE_AUTOLOAD=<save name> scripts/live-test.sh`
loads it automatically and adds extra colonists, injuries, mood thoughts, a trader, a small raid and wild animals (some in fogged cells). The hooks refuse to act unless the save-data folder is the scratch folder.

## Safe rules
Never run against the real profile. Work on copies of saves, never the originals.

## Verified live on 1.6.4633 (GOG Linux), see docs/STATUS.md for results and gaps.
