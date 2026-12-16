# Changelog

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
