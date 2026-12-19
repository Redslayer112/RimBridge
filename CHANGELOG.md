# Changelog

## 0.8.1
- **Colonists, slaves and prisoners are kept apart everywhere.** `get_colonists` lists them in three tables (colonists, slaves, prisoners) and takes a `kinds` filter; the work and assignments views add a role column when slaves are listed; `get_rooms` lists colonists and slaves without a bed separately; the colony header counts each kind; the checkup labels slaves and does not judge prisoners. New reference topic `people` (sourced from the wiki) explains the three kinds.
- **Data corrections.** `population` in the colony section now counts free colonists only (the game's own counter includes slaves); `slaves` and `prisoners` are reported next to it, per map as well. The days-of-food estimate counts everybody who eats (colonists, slaves and prisoners) and reports `people_fed`. Assignments and genes carry `kind`.
- **Fixes.** The quest list no longer points at the removed `compare_quest_rewards` tool; the checkup no longer counts prisoners as colonists; a test now fails if any server text names a tool that does not exist.
- **No names from a save in the repository.** Test fixtures and goldens contain placeholders for colonists, slaves and prisoners, factions and their leaders, other factions' settlements, relatives of colonists, the ideoligion, custom storage names and the trader company; the sanitizer refuses to write a file in which an original name survives. The git history was rewritten to remove such names from past commits.

## 0.8.0
**Breaking for MCP users:** the tool set was streamlined (0.7.0 had 16 tools, 0.8.0 has 14) and prompts are gone. Renamed or merged: `get_work_schedules` is `get_colonists` with `view: work`; `get_assignments` is `get_colonists` with `view: assignments`; `get_bills` is `get_base_status` with topic `production`; `get_colony_overview` is replaced by `get_colony_checkup`; `compare_quest_rewards` is part of `get_quests`; `get_events` is part of `get_alerts`; `get_base_status` no longer includes animals (use `get_animals`).

**New data and tools**
- **Colony checkup** (`get_colony_checkup`, [docs/CHECKUP.md](docs/CHECKUP.md)): the entry point for "what is wrong / what next". It opens with the state of the colony and lists findings computed by fixed rules from one consistent snapshot (mental-break ranges, downed and bleeding colonists, work nobody covers, low and rotting food, power, beds, awful bedrooms, backlogs, hostiles, conditions), each with severity, evidence and the tool to look at next.
- **Game reference** (`get_game_reference`): the sourced RimWorld rules behind the numbers (mood and break thresholds, room mood per stage, nutrition, work priorities, temperature) and community heuristics labelled as opinions. The checkup reads the same constants.
- **Rooms and beds** (`get_rooms`): every room with the game's quality words (impressiveness, beauty, cleanliness, space), temperature, owners and furniture (end tables, dressers, lamps, statues), every bed with its owner, and colonists without a bed.
- **Slaves and prisoners** are people: `get_colonists` includes them (prisoners in their own table with interaction mode and resistance). `view: gear` shows weapon and apparel with condition.
- **Biotech, Ideology, Royalty** (`get_dlc`): xenotypes and genes, mechanitors and mechs; ideoligion, precepts and roles; titles, favor, permits, psylink level.
- **Base topics** in `get_base_status`: `production` (bills), `research` (current, startable, finished projects), `logistics` (turrets and walls, stockpiles and shelves, hauling, cleaning and repair backlogs, rotting food).
- **Game conditions** and the calendar in `get_map_environment`; **ore veins** (connected patches of uncovered ore with type, size, distance and direction; in fair mode only cells the player can see).
- `get_alerts` also shows hostiles in view and mental breaks and letters since a tick.

**Installation and updates**
- `rimbridge-mcp update` updates the MCP server and the installed mod to the latest release (`--check`, `--dry-run`, `--force`, `--game-dir`); downloads are checksum-verified and come from the exact release tag.
- `rimbridge-mcp --report` prints versions, platform, connection state and timings for bug reports (no token, no paths). An issue form collects Windows and macOS test reports.
- The agent installation guide is a release asset with a SHA-256 file; the README link no longer points at the `main` branch, and the guide requires showing every command to the user first.

**Server and API**
- The MCP server offers tools only: prompts and resources were removed because every one duplicated a tool. The server's instructions route any question to the right tool.
- The combined data endpoint is named `/snapshot`; `/all-info` remains as a deprecated alias so older `rimbridge-mcp` versions keep working with a newer mod.
- Slaves and prisoners appear in the `colonists` section with a `kind` field; the `animals` section no longer lists them.
- Rooms and logistics are captured in small steps spread over frames; steady-state cost stays at 0.18 ms per frame on average.
- Log lines start with `[RimBridge Live]` to distinguish them from the unrelated RimBridgeServer mod.

**Documentation and tests**
- RimWorld 1.7 (stable since 2026-12-04, Waylith engine) is analysed from the wiki and marked not verified.
- Real-data fixtures were re-captured for every section; scenario checks compare tool output with answers computed independently from the capture.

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
