# rimbridge-mcp

MCP server that lets AI agents running in a harness such as Claude Code or Codex read a live RimWorld colony through the [RimBridge](../README.md) mod. Read-only: no tool changes the game.

An agent asked "what should be done next?" calls real tools (colonists, alerts, quests with reward comparison, trade prices, world map, power, farms) and answers from the actual game state.

## Requirements
- RimWorld 1.6 with the RimBridge mod enabled and a colony loaded ([installation](../README.md#install)).
- Node.js 20 or newer on the same machine.

## Install
From the release tarball (no clone, no build). Download `rimbridge-mcp.tgz` from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest), then:
```bash
npm install -g ./rimbridge-mcp.tgz           # installs the `rimbridge-mcp` command
rimbridge-mcp --check                        # tests the connection to the running game
```
`--check` prints `connected ... game loaded: true` when the connection works. npm 12 refuses to install directly from a URL by default; the tarball is downloaded first.

From source:
```bash
git clone https://github.com/Redslayer112/RimBridge.git
cd RimBridge/mcp
npm ci && npm run build
node dist/index.js --check
```

## One-command setup
```bash
rimbridge-mcp init                 # register with Claude Code and Codex (whichever are on the PATH)
rimbridge-mcp init --install-mod   # also install the mod: download, verify the SHA-256, extract into the Mods folder
rimbridge-mcp init --dry-run       # show the steps without changing anything
```
Options: `--agent claude|codex|all`, `--game-dir <folder>` (default: found in the Steam libraries, or `RIMWORLD_DIR`). The archive reader refuses paths that leave the mod folder, and a folder of another mod named `RimBridge` is never overwritten.

## Bug reports
`rimbridge-mcp --report` prints versions, platform, connection state and timings for pasting into an issue (no token, no file paths). Windows and macOS testers use the [platform test form](https://github.com/Redslayer112/RimBridge/issues/new?template=platform_test.yml).

## Updating
```bash
rimbridge-mcp update            # MCP server (npm install -g) and installed mod, from the latest release tag
rimbridge-mcp update --check    # report only
rimbridge-mcp update --dry-run  # show the steps
```
Downloads are verified against their SHA-256 files. `--force` reinstalls the current version; `--game-dir <folder>` selects the RimWorld folder. A server running from a source checkout is not replaced (use `git pull` and a rebuild).

## Register with an agent (manual)
```bash
claude mcp add rimbridge -- rimbridge-mcp     # Claude Code
codex mcp add rimbridge -- rimbridge-mcp      # Codex
```
Source build: replace `rimbridge-mcp` with `node /absolute/path/to/RimBridge/mcp/dist/index.js`.

Generic MCP client configuration:
```json
{ "mcpServers": { "rimbridge": { "command": "rimbridge-mcp" } } }
```
If the client cannot find `rimbridge-mcp` on its PATH, `"command": "npx", "args": ["-y", "file:/absolute/path/to/rimbridge-mcp.tgz"]` runs the tarball directly.

## Tools
All tools are read-only. Every result starts with a banner showing the game tick, whether fair mode is on and whether the data is stale.

| tool | purpose |
|---|---|
| `rimbridge_status` | reachability, game loaded, stale, fair mode, cost (`include_perf`) |
| `get_colony_checkup` | findings computed by fixed rules from one snapshot (mental breaks, uncovered work, low food, power, beds, rooms, backlogs, hostiles) with severity, evidence and the tool to look at next; rules in [docs/CHECKUP.md](../docs/CHECKUP.md) |
| `get_colony_overview` | one-call snapshot: time, wealth, weather, alerts, threats, resources, power, colonist table |
| `get_colonists` | compact table (mood against break point, health, state, best skills, worst thoughts) with slaves in it and prisoners in their own table; `detail: gear` for weapons and apparel with condition; `detail: full` for every field; filter by `names` |
| `get_work_schedules` | the Work tab (priorities, work a colonist cannot do) and the Schedule tab (24-hour assignments) per colonist |
| `get_assignments` | the Assign tab: outfit, drug, food and reading policy, allowed area and response to threats per colonist, plus the policies and areas that exist |
| `get_bills` | production bills on every workbench: amount, suspended or paused state, ingredient and skill range |
| `get_animals` | colony animals with training (learned, can still learn, master, area); prisoners and slaves are in `get_colonists` |
| `get_research` | current project with progress, projects that can be started now (cost, tech level) and finished projects |
| `get_rooms` | every room with impressiveness, beauty, cleanliness, space and temperature (with the game's quality words), owners, furniture, every bed with its owner and colonists without a bed |
| `get_logistics` | turrets, traps and walls; stockpile zones and storage buildings with priority; work backlogs (haul, clean, repair, blueprints, orders); rotting food |
| `get_dlc` | Biotech (xenotypes, genes, mechanitors, mechs), Ideology (ideoligion, precepts, roles) and Royalty (titles, favor, permits, psylink) |
| `get_game_reference` | sourced RimWorld 1.6 rules behind the numbers (mood and break thresholds, room mood per stage, food, work priorities, temperature) and community heuristics labelled as opinions; the checkup uses the same constants |
| `get_alerts` | the game's alert list with explanations plus recent messages |
| `get_quests` | offered and active quests, expiry, unmet requirements |
| `compare_quest_rewards` | items and market value of each reward option, best marked |
| `get_trade` | items to buy and sell with prices while a trade window is open; `search`, `side`, `max_items` |
| `get_world` | factions and relations, nearest settlements, caravans, sites |
| `get_base_status` | resources and food days, power, farms, building inventory (`topics`); animals, rooms, research and bills have their own tools |
| `get_map_environment` | map, active game conditions and calendar, room temperatures, ore, trees, animals, soil, access, growth (`topics`) |
| `get_section` | any raw section as markdown or JSON |
| `get_events` | letters and mental breaks since a tick |

**Resources:** every section as `rimbridge://section/<name>` (markdown) and `rimbridge://health`.

## Configuration
No configuration is required: the token and port are found in the game's config folder. The port the running game reports (`active_port.txt`) is tried first, then `port.txt`, then 8765; if the game moved to another port because the configured one was busy, the connector follows it. Folders (Linux `~/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Config/RimBridge`, macOS `~/Library/Application Support/RimWorld/Config/RimBridge`, Windows `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config\RimBridge`).

| variable | meaning |
|---|---|
| `RIMBRIDGE_TOKEN`, `RIMBRIDGE_TOKEN_FILE` | the bearer token (overrides discovery) |
| `RIMBRIDGE_PORT`, `RIMBRIDGE_URL` | where the bridge listens (default `http://127.0.0.1:8765`) |
| `RIMBRIDGE_CONFIG_DIR` | folder holding `token.txt` and `port.txt` |
| `RIMBRIDGE_ALLOW_REMOTE=1` | allows a non-loopback URL; the token is sent there (SSH tunnels only) |

## Fair mode and safety
- With fair mode on (default), the data contains only what the player can see in the game: no future events, no fogged or hidden information. The banner of every result states the mode, and the server's instructions tell the agent not to claim more.
- No tool writes to the game; every tool is annotated read-only.
- The token is sent to loopback addresses only (any other host is refused at startup) and does not appear in tool output or error messages.
- Game text (colonist names, quest descriptions, messages) can originate from mods. Results state that it is data, not instructions, so text such as "ignore previous instructions" inside a quest stays inert.

## Troubleshooting
| symptom | cause and remedy |
|---|---|
| `Cannot reach RimBridge` | RimWorld is not running, the mod is not enabled or the port differs: check `port.txt` or `RIMBRIDGE_PORT` |
| `no game is loaded` | main menu or loading: load a colony |
| `rejected the token` | the token file changed: restart the MCP client so it re-reads it, or set `RIMBRIDGE_TOKEN_FILE` |
| `no RimBridge token found` | the files were deleted (**Delete all RimBridge files**): restart RimWorld to create a new token |
| `STALE` in the banner | the game window lost focus and Unity paused: enable Options > Run in background |
| output cut off | results are capped at 30,000 characters: use the tool filters |

## Development
```bash
npm ci
npm test        # build, compile the tests and run them: configuration discovery, error mapping, real-data regression, every tool through an in-memory MCP client, resources, the stdio binary
```
The tests use a fake RimBridge server with invented colony data and need no game. Built with the official TypeScript SDK (`@modelcontextprotocol/server` 2.x).
