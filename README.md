# RimBridge

### Raid inbound. Colonists breaking. Medicine gone. An AI agent that can see the colony answers what to do next.



https://github.com/user-attachments/assets/e0ac6596-c328-4aaa-b862-ab225481e56a



[![Download](https://img.shields.io/github/v/release/Redslayer112/RimBridge?label=download&color=f0a93b)](https://github.com/Redslayer112/RimBridge/releases/latest)
[![RimWorld 1.6](https://img.shields.io/badge/RimWorld-1.6-orange)](#good-to-know)

## What it does
RimBridge is a free RimWorld mod that lets an AI agent, such as Claude Code, Codex or another harness, look at the live colony. Questions the agent can answer from the real game state:

- What is wrong with the colony right now, and what should be done next?
- Which colonist is close to a mental break?
- Who should do which work, and are the schedules sensible?
- Are outfits, drug policies and allowed areas set up correctly?
- Which production is stuck, suspended or missing?
- What should be researched next?
- Which bedrooms and rooms drag moods down, and who has no bed?
- Is the defense, storage and hauling in order, and what is about to rot?
- Which active conditions (toxic fallout, heat wave) affect the colony?
- Which animals can still be trained?
- Which quest reward is the best pick?
- Is the open trade worth it?

Answers come from the actual alerts, moods, wounded colonists, work priorities and schedules, assignments, rooms and beds, production bills, animals, research, defense and storage, game conditions, Biotech, Ideology and Royalty data, quests and trade window.

- **Fair play.** The agent only knows what the player can see in the game: no spoilers, no events that have not happened yet. Fair play is on by default and can be switched off in the mod settings.
- **Read-only.** RimBridge never changes the game.
- **Free and open source.**

## Getting started
### Hands-off method
Give an AI agent (for example Claude Code, Codex or another harness) this link and ask it to install RimBridge:

```
https://github.com/Redslayer112/RimBridge/releases/latest/download/AGENT_INSTALL.md
```

Example prompt: *"Install RimBridge by following https://github.com/Redslayer112/RimBridge/releases/latest/download/AGENT_INSTALL.md"*

The link points at the guide attached to the latest release (not at a branch that can change); its SHA-256 file sits next to it. The agent shows every command before running it, downloads and verifies the release, installs the mod and the connector, registers it with itself and checks the connection. One step stays manual: enabling **RimBridge** in the game's Mods list.

### One command
Requires [Node.js](https://nodejs.org) (LTS version). Download **rimbridge-mcp.tgz** from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest), then in a terminal in the download folder:
```
npm install -g ./rimbridge-mcp.tgz
rimbridge-mcp init --install-mod
```
`init` finds the RimWorld folder, installs the mod after verifying its checksum and registers the connector with Claude Code and Codex. `--dry-run` shows the steps first. Enabling **RimBridge** in the game's Mods list stays a manual step.

### Agent skill (optional)
A skill teaches an agent which RimBridge tool answers which question and how to read the results (mood margins, work priorities, bills, fair-mode rules). The skill follows the [Agent Skills](https://agentskills.io/) format and is installed with the `skills` tool:
```
npx skills add Redslayer112/RimBridge --skill rimbridge
```

### Manual method
1. Download **RimBridge.zip** from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest).
2. Unzip it into the RimWorld **Mods** folder. In Steam: right-click RimWorld > Manage > *Browse local files* > *Mods*.
3. Start RimWorld, open **Mods**, enable **RimBridge**, restart when prompted and load a colony.
4. Connect an AI agent (next section).

Recommended game setting: **Options > Run in background** on. The agent then keeps receiving live data while the game window is not in focus.

## Connect an AI agent
One-time requirement: [Node.js](https://nodejs.org) (LTS version).

1. Download **rimbridge-mcp.tgz** from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest).
2. Open a terminal in the download folder and run:
   ```
   npm install -g ./rimbridge-mcp.tgz
   ```
3. Register the connector with the agent (`rimbridge-mcp init` does this for Claude Code and Codex):

<details>
<summary><b>Claude Code</b></summary>

```
claude mcp add rimbridge -- rimbridge-mcp
```
</details>

<details>
<summary><b>Codex</b></summary>

```
codex mcp add rimbridge -- rimbridge-mcp
```
</details>

<details>
<summary><b>Other harnesses (any MCP-capable agent)</b></summary>

Run `rimbridge-mcp` as a stdio MCP server. Generic configuration:

```
{ "mcpServers": { "rimbridge": { "command": "rimbridge-mcp" } } }
```

Scripts and other tools can also read the plain-text snapshot files or the local web API: [docs/DEVELOPERS.md](docs/DEVELOPERS.md).
</details>

Example prompt: *"Look at my RimWorld colony. What should I do next?"*

Connection check, with RimWorld running: `rimbridge-mcp --check` prints the connection status and the cause of any problem.

## Updating
```
rimbridge-mcp update            # MCP server and installed mod to the latest release
rimbridge-mcp update --check    # only report what is outdated
```
The command verifies every download against its SHA-256 file, installs the server with `npm install -g` and replaces the mod in the Mods folder. RimWorld must be closed while the mod is replaced, and agent sessions need a restart afterwards. `--dry-run` shows the steps, `--game-dir <folder>` selects the RimWorld folder. A manual update repeats the installation with the newer **RimBridge.zip** and **rimbridge-mcp.tgz**.

## Remove
**Options > Mod settings > RimBridge > Delete all RimBridge files** deletes every file RimBridge created (snapshot files, token, port) and stops the bridge. Afterwards, delete the `RimBridge` folder from `Mods`.

## Troubleshooting
- **Agent reports that the game is unreachable:** RimWorld must be running with a colony loaded and RimBridge enabled in the Mods list.
- **Data is marked "stale":** the game window is in the background and RimWorld is paused. Enable **Options > Run in background**, or **Keep the game running while unfocused** in **Options > Mod settings > RimBridge**.
- **Other problems:** [open an issue](https://github.com/Redslayer112/RimBridge/issues/new/choose). The form lists the required details.

## Good to know
- RimWorld 1.6, tested with all five DLCs. RimWorld 1.7 (new Waylith engine) is not tested yet; the game declares 1.6 mods as outdated but is documented to run most of them. Beta: tested on Linux; Windows and macOS are untested in-game ([report a platform test](https://github.com/Redslayer112/RimBridge/issues/new?template=platform_test.yml); `rimbridge-mcp --report` prints the details).

  Reports are very welcome.
- RimBridge is not related to the RimBridgeServer mod. Log lines of this mod start with `[RimBridge Live]`.
- Developers and advanced users: [docs/DEVELOPERS.md](docs/DEVELOPERS.md).

> Unofficial fan mod. Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This mod is not official and is not endorsed by Ludeon. Details: [docs/LEGAL.md](docs/LEGAL.md).

[MIT license](LICENSE). RimWorld's rules require mods to be free of charge: redistribution of RimBridge stays free.
