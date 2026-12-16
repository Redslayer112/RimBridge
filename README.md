# RimBridge

### Raid coming, colonists cracking, medicine gone? Ask your AI what to do, and it can finally see your colony.

<p align="center">
  <a href="docs/media/rimbridge-v0.5.mp4"><img src="docs/media/rimbridge-poster.jpg" width="760" alt="Watch the 30-second RimBridge video"></a><br>
  <sub>▶ Click to watch the 30-second video</sub>
</p>

[![Download](https://img.shields.io/github/v/release/Redslayer112/RimBridge?label=download&color=f0a93b)](https://github.com/Redslayer112/RimBridge/releases/latest)
[![RimWorld 1.6](https://img.shields.io/badge/RimWorld-1.6-orange)](#good-to-know)
[![Free](https://img.shields.io/badge/price-free-brightgreen)](LICENSE)

## What is it?
RimBridge is a free RimWorld mod that lets an AI helper (like Claude) **look at your colony**. Instead of you typing out everything that's going wrong, you just ask:

- *"What should I do next?"*
- *"Who is about to have a mental break?"*
- *"Which quest reward should I pick?"*
- *"Is this trade worth it?"*

and it answers from your real alerts, moods, wounded colonists, quests and trade window.

- **It plays fair.** It only knows what you can see in the game: no spoilers, no peeking at raids that haven't happened. (You can switch this off in the mod settings if you want a more powerful helper.)
- **It can't change your game.** It only reads.
- **It's free and open source.**

## Install
**1. Get the mod.** Download **RimBridge-0.5.0.zip** from the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest). Unzip it into your RimWorld **Mods** folder. (Steam: right-click RimWorld > Manage > *Browse local files* > open *Mods*.)

**2. Turn it on.** Start RimWorld, open **Mods**, tick **RimBridge**, restart if the game asks, and load your colony. Tip: switch on **Options > Run in background** so your AI keeps seeing your colony while you switch windows.

**3. Connect your AI.** Pick the one you use:

<details>
<summary><b>Claude Desktop</b> (about 5 minutes, one-time setup)</summary>

1. Install [Node.js](https://nodejs.org) (the "LTS" download). You only do this once.
2. From the [latest release](https://github.com/Redslayer112/RimBridge/releases/latest), also download **rimbridge-mcp-0.5.0.tgz**.
3. Open a terminal in the folder where you saved it (Windows: type `cmd` in the folder's address bar; Mac/Linux: open Terminal there) and run:
   ```
   npm install -g ./rimbridge-mcp-0.5.0.tgz
   ```
4. In Claude Desktop open **Settings > Developer > Edit Config** and add:
   ```
   { "mcpServers": { "rimbridge": { "command": "rimbridge-mcp" } } }
   ```
5. Restart Claude Desktop, then ask: *"Look at my RimWorld colony. What should I do next?"*

Not working? With RimWorld running, type `rimbridge-mcp --check` in the terminal: it tells you what's wrong.
</details>

<details>
<summary><b>Claude Code</b></summary>

After step 3 above (Node.js and the install command), run once:
```
claude mcp add rimbridge -- rimbridge-mcp
```
</details>

<details>
<summary><b>Another AI app or a script</b></summary>

RimBridge also writes plain text files and has a small local web API that other tools can read. See [docs/DEVELOPERS.md](docs/DEVELOPERS.md).
</details>

To remove it, delete the `RimBridge` folder from `Mods`.

## If something's off
- **The AI says the game isn't running or can't be reached:** make sure RimWorld is open with a colony loaded, and RimBridge is ticked in the Mods list.
- **It says the data is "stale":** the game window was in the background and RimWorld paused. Switch on **Options > Run in background**, or tick *Keep the game running while unfocused* in **Options > Mod settings > RimBridge**.
- **Anything else:** [open an issue](https://github.com/Redslayer112/RimBridge/issues/new/choose); the form tells you what to include.

## Good to know
- Made for **RimWorld 1.6** and tested with all five DLCs. This is a **beta**: it has been tested on Linux; Windows and Mac should work but haven't been tried in-game yet. The Claude connection has been tested with the official MCP test tools; Claude Desktop itself is the next thing we'd like confirmed. Reports are very welcome.
- Nothing leaves your computer: RimBridge only talks to AI apps running on the same machine.
- Developers and advanced users: [docs/DEVELOPERS.md](docs/DEVELOPERS.md).

> Unofficial fan mod. Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This mod is not official and is not endorsed by Ludeon. More in [docs/LEGAL.md](docs/LEGAL.md).

[MIT license](LICENSE). Since RimWorld's rules say mods must be free, if you share RimBridge please keep it free.
