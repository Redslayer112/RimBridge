# Changelog

## Unreleased
- **Tools streamlined from 22 to 14.** Merged, with no loss of function: `get_work_schedules` and `get_assignments` are views of `get_colonists` (`view: work`, `view: assignments`); `get_bills`, `get_research` and `get_logistics` are topics of `get_base_status`; `compare_quest_rewards` is part of `get_quests`; `get_events` is part of `get_alerts` (which now also shows hostiles in view). `get_colony_overview` is gone: its facts open the `get_colony_checkup` output and its other parts duplicated existing tools.
- **MCP resources removed** (27 section resources, 6 reference resources, health): every one duplicated a tool (`get_section`, `get_game_reference`, `rimbridge_status`).
- **Slaves and prisoners are people**: the `colonists` section (and `get_colonists`) includes them with a `kind` field; prisoners carry their interaction mode and resistance and have their own table. The animals section no longer contains prisoners and slaves. Work tables and the colony checkup leave prisoners out.
- `get_colonists detail: gear`: weapon and apparel per person with quality and condition, and the worn-out pieces.
- **Room furniture**: each room lists its furniture and decoration (end tables, dressers, lamps, plants, statues), without wiring and animal beds.
- **Ore veins** (`tile.ore_veins`, in `get_map_environment`): connected patches of uncovered ore with type, size, distance and direction. In fair mode only cells the player can see are counted.
- `get_base_status` no longer repeats the animals; animals, rooms, research and bills have their own tools.
- **MCP prompts removed.** The server's instructions now route any question to the right tool, so players are not limited to six canned requests.
- **`get_game_reference` tool and `rimbridge://reference/<topic>` resources**: the sourced RimWorld rules behind the numbers (mood and break thresholds, room mood per stage, nutrition, work priorities, temperature) and community heuristics labelled as opinions. The colony checkup reads the same constants, so text and rules cannot disagree.
- The combined endpoint is named `/snapshot` (one consistent snapshot of the chosen sections). `/all-info` remains as a deprecated alias so older `rimbridge-mcp` versions keep working with a newer mod.
- Documentation: RimWorld 1.7 (stable since 2026-12-04, Waylith engine) is analysed from the wiki and marked not verified.
- Log lines start with `[RimBridge Live]` instead of `[RimBridge]`, so they are distinguishable from the unrelated RimBridgeServer mod.
- **`rimbridge-mcp --report`** prints versions, platform, connection state and timings for bug reports (no token, no paths); issue form for platform test reports (Windows, macOS).
- **Colony checkup** (`get_colony_checkup` tool, `docs/CHECKUP.md`): findings computed by fixed rules from one consistent snapshot, with severity, evidence and the tool to look at next. The rules use documented game mechanics from the RimWorld wiki (mental break ranges, nutrition, room mood effects) and are tested on the real fixtures.
- The agent installation guide is a release asset with a SHA-256 file; the README link no longer points at the `main` branch. The guide requires showing every command to the user first.
- **Rooms and beds** (`rooms` section, `get_rooms` tool): every room with role, impressiveness, beauty, cleanliness, space, temperature and owners, with the game's quality words, every bed with its owners, and the colonists without a bed.
- **Game conditions** (`conditions` section, topic of `get_map_environment`): active conditions of the map and the world with time left, season, day of season and year. The game has no forecast and none is reported.
- **Biotech, Ideology, Royalty** (`dlc` section, `get_dlc` tool): xenotypes and genes, mechanitors and mechs; ideoligion, memes, precepts and roles; titles, favor, permits and psylink level.
- **Defense, storage and backlogs** (`logistics` section, `get_logistics` tool): turrets, traps and walls; stockpile zones and shelves with priority and filter; items to haul, filth, repairs, blueprints and orders; rotting food.
- Rooms and logistics are captured in small steps spread over frames.
- **`rimbridge-mcp update`**: updates the MCP server (checksum verified, installed with `npm install -g`) and the installed mod to the latest release; `--check` only reports, `--dry-run` shows the steps, `--force` reinstalls, `--game-dir` selects the RimWorld folder. Assets come from the exact release tag.
- Research: the list of finished projects (`infrastructure.research.finished_projects`) and the `get_research` tool (current project, startable projects with cost and tech level, finished projects).

## 0.7.0
- **`rimbridge-mcp init`**: one command that finds the RimWorld folder (Steam libraries), registers the server with Claude Code and Codex, and with `--install-mod` downloads the latest `RimBridge.zip`, verifies its SHA-256 and extracts it into the `Mods` folder. `--dry-run` shows the steps without changing anything. The archive reader rejects unsafe paths.
- **Assign tab data** (`assignments` section, `get_assignments` tool): outfit, drug, food and reading policy, allowed area and response to threats for every colonist, plus the policies and areas that exist and how many colonists use each.
- **Bills** (`bills` section, `get_bills` tool): every production bill on every workbench with amount, suspended or paused state, ingredient range and skill range.
- **Animal training** (`animals.training`, `get_animals` tool): learned skills, skills that can still be learned, master and allowed area for each colony animal, together with prisoners and slaves.
- Research: `infrastructure.research.available` lists the projects that can be started now with label, cost and tech level.
- Mood thoughts without a display label report the internal name instead of omitting the label.
- Agent skill `skills/rimbridge/SKILL.md` (Agent Skills format): which tool answers which question, how to read mood, work, bills and animal data, and the fair-mode and stale-data rules. Installed with `npx skills add Redslayer112/RimBridge --skill rimbridge`. A test checks that every tool it names exists.
- Release tooling: `scripts/publish.sh` creates the GitHub release (checks a clean, pushed, CI-green commit and consistent versions first); `.github/workflows/release-verify.yml` re-checks every published release (checksums, archive layout, no test hooks, installation with `init --install-mod` on Linux and Windows); CI checks that all component versions agree.
- The test-hook guard in the build now detects hooks in both string encodings. The previous check searched only one encoding and could not detect hooks; no released build contained hooks.
- Tests: real-data fixtures re-captured and extended (assignments, bills, animal training); servers in tests start through a retrying free-port helper.

## 0.5.1
- Intro video extended to 44 seconds: work and schedule scene, hands-off install scene, "Claude Code, Codex and other harnesses" outro.
- Hands-off installation: `docs/AGENT_INSTALL.md` lets an agent (Claude Code, Codex) install RimBridge from one link. Release assets have version-free names (`RimBridge.zip`, `rimbridge-mcp.tgz`).
- Built-in HTTP server on a loopback `TcpListener` as automatic fallback when `HttpListener` cannot start; `RIMBRIDGE_SERVER` forces a transport. Both transports run the same server test suite.
- Port auto-pick: the next free port is used when the configured one is busy; the port in use is published in `active_port.txt` and `/health`, and the MCP server follows it.
- Demand-driven capture: slower while the game is paused, stopped while no program asks for data and snapshot files are off.
- Colonists report the Work tab (`work`) and the Schedule tab (`schedule`, `schedule_now`); new MCP tool `get_work_schedules` and prompt `optimize-work-and-schedules`.
- Regression tests over sanitized real data in both suites (golden markdown, field contracts, exporter and server paths).
- **Delete all RimBridge files** button in the mod settings: removes the snapshot files, token, port and folder files, stops the bridge and switches the snapshot export off. A confirmation dialog precedes the deletion.
- README rewritten as a short player guide; technical documentation moved to `docs/DEVELOPERS.md`. All documents use an impersonal, present-tense style.
- Agent setup for Claude Code and Codex.
- Error and status messages reworded as statements.

## 0.5.0 (beta)
First public release.

**Mod**
- Read-only localhost bridge for RimWorld 1.6: colonists (mood thoughts, skills, health with permanent and needs-treatment flags), quests with reward options, power, farms, growth map, rooms, factions, world map (nearest settlements plus a per-faction summary of all of them), alerts, message log, trade offers while a trade window is open, multi-map overview.
- Fair mode on by default: only what the player can see; no future events. Only the player can switch it off in the mod settings.
- Markdown snapshot files, `?format=md`, `/perf` timing statistics, time-sliced capture (no frame hitches), owner-only token and export folder, stale snapshots served flagged instead of an error.

**MCP server (`mcp/`)**
- 12 read-only tools, one resource per section, 5 prompts. Token and port discovery. The token is sent to loopback addresses only. Verified end to end against the live game.

**Distribution**
- `RimBridge-0.5.0.zip` (mod) and `rimbridge-mcp-0.5.0.tgz` (MCP server), each with a SHA-256 file, plus an intro video (`docs/media`).

**Limits**
- Verified on RimWorld 1.6.4633 on Linux. The core library is tested by CI on Linux, Windows and macOS and the MCP server on Linux and Windows; the mod has not run in-game on Windows or macOS. RimWorld 1.7, 30+ colonist colonies and Anomaly invisible entities are untested.
