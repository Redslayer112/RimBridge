# RimBridge

**v0.5.0 (beta)**: first public release, verified on RimWorld 1.6 / Linux.

[![tests](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml/badge.svg)](https://github.com/Redslayer112/RimBridge/actions/workflows/ci.yml)
[![license: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![RimWorld 1.6](https://img.shields.io/badge/RimWorld-1.6-orange)

A **read-only** RimWorld mod that lets a local AI tool or script see your live colony: colonists (mood, skills, health), quests with reward options, power, farms, rooms, factions, the world map, alerts, trade offers and more. Ask "what should I do now?" and get an answer grounded in the real game state.

It never changes the game. It listens on `127.0.0.1` only, behind a bearer token, and its **fair mode** (on by default) reports only what you could see in the game yourself, never future events or hidden information.

> Unofficial fan project. Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This mod is not official and is not endorsed by Ludeon. See [docs/LEGAL.md](docs/LEGAL.md).

<p align="center">
  <a href="docs/media/rimbridge-v0.5.mp4"><img src="docs/media/rimbridge-poster.jpg" width="760" alt="Watch the 30-second RimBridge video"></a><br>
  <sub>▶ Click to watch the 30-second video</sub>
</p>

## In plain words
RimWorld colonies get complicated fast: alerts, moods, wounded colonists, quests, traders. If you ask an AI helper for advice, it cannot see any of that, so it guesses.

RimBridge lets your AI helper (like Claude) look at your colony, so it can answer real questions: *Who is about to break down? Which quest reward should I pick? Is this trade worth it? What should I build next?*

- **It plays fair.** It only knows what you can see in the game. No spoilers, no peeking at what has not happened yet.
- **It cannot change your game.** It only reads.
- **It is free and open source.**

## Install (players, about 2 minutes)
No programming tools needed.
1. Download `RimBridge-<version>.zip` from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest). (Optional: check it against the `.sha256` file next to it.)
2. Unzip it into your RimWorld `Mods` folder so that `Mods/RimBridge/About/About.xml` exists. Easiest way to find the folder: in Steam, right-click RimWorld > Manage > **Browse local files**, then open `Mods`.
3. Start RimWorld, open **Mods**, tick **RimBridge**, restart if asked, then load or start a colony. The game log shows `[RimBridge] ... ready` when it works.
4. Check it: **Options > Mod settings > RimBridge** shows the folder where the snapshot files are written. Open `health.md` there; it should say `game_loaded: yes`.
5. Point your AI tool at it (any one of these):
   - **Files:** let the tool read that folder: `health.md` links to one markdown file per topic (`colonists.md`, `quests.md`, `trade.md`, `alerts.md`, ...).
   - **HTTP:** `curl -H "Authorization: Bearer <token>" "http://127.0.0.1:8765/colonists?format=md"`. The token is in `<save data>/Config/RimBridge/token.txt`; port 8765 (change with `port.txt` beside it or env `RIMBRIDGE_PORT`).
   - **MCP:** download `rimbridge-mcp-<version>.tgz` from the same release and run `npm install -g ./rimbridge-mcp-<version>.tgz`; then `claude mcp add rimbridge -- rimbridge-mcp` (Claude Code) or see [mcp/README.md](mcp/README.md) for Claude Desktop. It adds ready-made tools like `get_colonists`, `compare_quest_rewards` and `get_trade`, plus prompts such as "what should I do next?".

To uninstall, delete `Mods/RimBridge`. Works with RimWorld **1.6** (built against 1.6.4633). Tested on Linux; Windows and macOS are expected to work but untested ([docs/COMPATIBILITY.md](docs/COMPATIBILITY.md)).

## Turn on "Run in background" (recommended)
Unity pauses the whole game loop when the window loses focus. The bridge then serves the last snapshot flagged `stale: true` (the game is frozen, so it is still accurate). To keep it live while you work in another window, enable **Options > Run in background**, or tick **Keep the game running while unfocused** in Mod settings > RimBridge.

## Fair mode
On by default: only what you can see in the game is reported (unfogged map cells, the world map, offered quests, open trade windows). Never future events (queued incidents, storyteller points), quest internals, or fogged and hidden things. Only the player can switch it off (Options > Mod settings > RimBridge), with a warning; no request can override it. With it off, the bridge also exposes hidden information, which can spoil the game.

## What it reports
22 data sections: `colony`, `world`, `colonists`, `threats`, `resources`, `power`, `farms`, `infrastructure`, `animals`, `map`, `environment`, `tile`, `growth`, `access`, `maps`, `world_map`, `alerts`, `message_log`, `trade`, `quests`, `incidents`, `events`; plus `/health`, `/perf`, `/all-info`. Full field list: [docs/API.md](docs/API.md).

## How it works
```
 game thread (time-sliced, 3 ms/frame)        background threads
 ┌──────────────────────────────┐   atomic    ┌─────────────────────────┐
 │ collectors read game state   │──snapshot──▶│ HTTP server (loopback)  │ JSON / ?format=md
 │ one section / colonist / 1k  │   swap      │ markdown exporter       │──▶ health.md, colonists.md, ...
 │ cells per step, fair-mode    │             └─────────────────────────┘
 │ filtered at the source       │      immutable snapshots: readers never touch game objects
 └──────────────────────────────┘
```

## Stats
| | |
|---|---|
| Code | ~3,000 lines of C# (Core library 1,226, mod 1,807) + ~1,100 lines of TypeScript (MCP), with ~1,500 lines of tests |
| Tests | 60 unit tests for the mod's core (Linux, Windows, macOS in CI) + 30 for the MCP server (Linux, Windows; Node 20/22/24); none need the game |
| Data | 22 sections, about 78 KB as markdown for a 17-colonist colony |
| Bridge cost | per frame: 0.2 ms average, 3 ms 95th percentile, 5 ms max (17 colonists, 250x250 map); a full capture cycle takes about 270 ms and ~20 ms of CPU |
| Verified live | RimWorld 1.6.4633 on Linux (see [docs/STATUS.md](docs/STATUS.md)) |

Live numbers for your own game: `/perf`.

## Known limits
- **Settlements:** `/world_map` lists the 60 nearest settlements of other factions (the game can have 250+); `settlements_total` shows the full count.
- **Maps:** detailed sections describe the home map. `/maps` lists every loaded map, but there is no per-map detail or `?map=` selector yet.
- **Trade:** offers exist only while a trade window is open, which is when the player can see them.
- **Growth map** assumes daylight and uses the crop's fertility factor only.
- Tested on RimWorld 1.6 / Linux only. Windows, macOS, Proton and 1.7 are analysed in [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md) but not tested.

## Security
Loopback only, bearer token required, GET only. The token file and export folder are owner-only on Linux/macOS, a foreign `Host` header is rejected, and web pages cannot call it. Anything holding your token can read your colony state, so do not share it. See [SECURITY.md](SECURITY.md).

## Development
- Build from source (needs the .NET SDK and your RimWorld install): `RIMWORLD_DIR=<game folder> scripts/build.sh`; the player zip comes from `scripts/release.sh`.
- Unit tests, no game needed: `scripts/test.sh`
- Throwaway-colony live test on an isolated profile: [docs/TESTING.md](docs/TESTING.md)
- Contributing rules (read-only, fair mode, no game files): [CONTRIBUTING.md](CONTRIBUTING.md)
- Layout: `mcp/` (MCP server, TypeScript), `src/RimBridge.Core` (JSON, server, snapshots, exporter; no game references; net472 + net10.0), `src/RimBridge` (the mod; reads the game on the main thread), `tests/`, `scripts/`, `docs/`, `mod/RimBridge` (About.xml; built DLLs are staged here but not committed).
- Version history: [CHANGELOG.md](CHANGELOG.md). Status and ideas: [docs/STATUS.md](docs/STATUS.md).

## License
[MIT](LICENSE). RimWorld's EULA requires mods to be distributed **free of charge** and without ads, so if you redistribute RimBridge, keep it free and keep the disclaimer above. EULA compliance review, trademark, privacy and third-party notes: [docs/LEGAL.md](docs/LEGAL.md).
