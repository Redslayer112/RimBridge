# rimbridge-mcp

An [MCP](https://modelcontextprotocol.io) server that lets Claude Code, Claude Desktop and any other MCP client **read a live RimWorld colony** through the [RimBridge](../README.md) mod. It is read-only: nothing here can change the game.

Ask "what should I do next?" and the model calls real tools (colonists, alerts, quests with reward comparison, trade prices, world map, power, farms...) instead of guessing.

## Requirements
- RimWorld 1.6 with the RimBridge mod enabled and a colony loaded (see the [main README](../README.md#install-players-about-2-minutes)).
- Node.js 20 or newer on the same machine.

## Install
**Easiest (no clone, no build):** download `rimbridge-mcp-0.5.0.tgz` from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest), then:
```bash
npm install -g ./rimbridge-mcp-0.5.0.tgz     # installs the `rimbridge-mcp` command
rimbridge-mcp --check                        # tests the connection to your running game
```
`--check` prints `connected ... game loaded: true` when everything works. (Download first: npm 12 refuses to install straight from a URL by default.)

**From source:**
```bash
git clone https://github.com/Redslayer112/RimBridge.git
cd RimBridge/mcp
npm ci && npm run build
node dist/index.js --check
```
`--check` finds the token and port automatically (see below).

## Connect a client
**Claude Code**
```bash
claude mcp add rimbridge -- rimbridge-mcp
# from a source build instead:
claude mcp add rimbridge -- node /absolute/path/to/RimBridge/mcp/dist/index.js
```
**Claude Desktop** (`claude_desktop_config.json`)
```json
{ "mcpServers": { "rimbridge": { "command": "rimbridge-mcp" } } }
```
If the app cannot find `rimbridge-mcp` on its PATH, run it without a global install: `"command": "npx", "args": ["-y", "file:/absolute/path/to/rimbridge-mcp-0.5.0.tgz"]`.
Any other MCP client: run `rimbridge-mcp` (or `node dist/index.js`) as a stdio server.

## What it offers
**Tools** (all read-only; every result starts with a banner showing the game tick, whether fair mode is on, and whether the data is stale):

| tool | use it for |
|---|---|
| `rimbridge_status` | is the game reachable, loaded, stale; fair mode; cost (`include_perf`) |
| `get_colony_overview` | one-call snapshot: time, wealth, weather, alerts, threats, resources, power, colonist table |
| `get_colonists` | compact table (mood vs break point, health, state, best skills, worst thoughts) or `detail: full`; filter by `names` |
| `get_alerts` | the game's alert list with explanations plus recent messages ("Hen died of malnutrition") |
| `get_quests` | offered/active quests, expiry, unmet requirements |
| `compare_quest_rewards` | each reward option's items and market value, best marked |
| `get_trade` | what you can buy/sell with prices while a trade window is open; `search`, `side`, `max_items` |
| `get_world` | factions and relations, nearest settlements, caravans, sites |
| `get_base_status` | resources, power, farms, infrastructure, animals (`topics`) |
| `get_map_environment` | map, room temperatures, ore/trees/animals/soil, access, growth (`topics`) |
| `get_section` | any raw section as markdown or JSON |
| `get_events` | letters and mental breaks since a tick |

**Resources:** every section as `rimbridge://section/<name>` (markdown) plus `rimbridge://health`.
**Prompts:** `what-should-i-do-next` (optional `focus`), `colony-health-check`, `review-quests`, `evaluate-trade`, `plan-farms`.

## Configuration
Normally none: the server finds `token.txt` and `port.txt` in the game's config folder (Linux `~/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Config/RimBridge`, macOS `~/Library/Application Support/RimWorld/Config/RimBridge`, Windows `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config\RimBridge`).

| variable | meaning |
|---|---|
| `RIMBRIDGE_TOKEN` / `RIMBRIDGE_TOKEN_FILE` | the bearer token (overrides discovery) |
| `RIMBRIDGE_PORT` / `RIMBRIDGE_URL` | where the bridge listens (default `http://127.0.0.1:8765`) |
| `RIMBRIDGE_CONFIG_DIR` | folder holding `token.txt` / `port.txt` |
| `RIMBRIDGE_ALLOW_REMOTE=1` | allow a non-loopback URL (the token is sent there: only for an SSH tunnel you trust) |

## Fair mode and safety
- The mod's **fair mode** (on by default) means the model only ever sees what the player can see in-game: no future events, no fogged or hidden information. The banner on every result says so, and the built-in prompts tell the model not to claim more.
- The server **never writes** to the game; every tool is annotated read-only.
- The token is sent only to loopback addresses (otherwise the server refuses to start) and never appears in tool output or error messages.
- Game text (colonist names, quest descriptions, messages) can come from mods. Results carry a note that it is data, not instructions, so text like "ignore previous instructions" inside a quest stays inert.

## Troubleshooting
| symptom | cause / fix |
|---|---|
| `Cannot reach RimBridge` | game not running, mod not enabled, or a different port: check `port.txt` / `RIMBRIDGE_PORT` |
| `no game is loaded` | at the main menu or still loading: load a colony |
| `rejected the token` | the token file changed: restart the MCP client so it re-reads it, or set `RIMBRIDGE_TOKEN_FILE` |
| `STALE` in the banner | the game window lost focus (Unity pauses). Turn on Options > Run in background |
| output cut off | results are capped at 30,000 characters; use the tools' filters |

## Development
```bash
npm ci
npm test        # builds, compiles the tests, runs 30 tests: config discovery, error mapping, every tool via an in-memory MCP client, resources, prompts, the stdio binary
```
The tests run against a fake RimBridge server with invented colony data; they need no game. Built with the official TypeScript SDK (`@modelcontextprotocol/server` 2.x).
