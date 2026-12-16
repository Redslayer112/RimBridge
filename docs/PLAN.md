# RimBridge — original design plan (historical)

> Written before implementation. It is kept for the reasoning (1.6/1.7 compatibility, snapshot architecture). For what exists today see `STATUS.md` and `API.md`; where they disagree, they win.

Read-only bridge mod for RimWorld 1.6 + 1.7. Serves live game state as JSON on 127.0.0.1 so an LLM (via MCP or plain HTTP) can answer "what should I do now?" from real data.

Status legend: [V] verified from sources, [U] unverified, must check by decompiling Assembly-CSharp.dll on each version.

## 1. Architecture

- Game thread: a GameComponent copies needed state into an immutable snapshot every N ticks (default ~250).
- Server thread: HttpListener on 127.0.0.1 only reads the latest snapshot. It never touches live game objects.
- Reason: 1.7 runs on the Waylith engine; threading/networking rules for mods are not documented on the wiki page [U]. Snapshot design avoids depending on them.
- Fail-soft: any hook/serializer/server failure is caught, logged, and disables only that feature. Never crash the game.
- Read-only in v1. No endpoint mutates game state.

## 2. Version compatibility

One shared source tree, two builds.

| | 1.6 | 1.7 |
|---|---|---|
| Target | net472 | net10.0 [V] |
| Harmony | 2.x | 3.0 (3.0-rc2 or newer) [V] |
| Output | 1.6/Assemblies/ | 1.7/Assemblies/ |

- Single SDK-style csproj, TargetFrameworks net472;net10.0, per-target conditions.
- AppendTargetFrameworkToOutputPath=false [V]. Use PatchAll(Assembly), not zero-arg PatchAll [V].
- 1.7 references: Assembly-CSharp.dll, UnityStubs.dll, Waylith.dll [V]. Remove Unity DLL refs on the 1.7 build [V].
- Version differences go behind #if or a small adapter layer. Snapshot types, JSON, HTTP, endpoints stay shared.
- About.xml lists both versions; LoadFolders.xml routes each to its assembly folder.
- Tooling: VS2026 or Rider 2026 (older do not support .NET 10) [V]. 1.6 build needs the .NET Framework 4.7.2 targeting pack.
- Startup version check; if a hook target is missing, disable that feature and log.
- Debugging on 1.7: attach IDE directly, Doorstop not needed [V]. Logs: new Logs/Player.log location [V].

## 3. Endpoints

All responses include: tick, snapshot_age_ticks, game_version. 503 with message when no save is loaded.

| Endpoint | Content |
|---|---|
| GET /health | game version, mod version, tick, map loaded |
| GET /colonists | name, health, mood, needs, job, injuries, skills, traits, relationships, work priorities, gear |
| GET /threats | active raids/incidents, visible hostiles, recent letters |
| GET /resources | stockpile counts, wealth, food days, power |
| GET /map | biome, season, weather, temperature, colony location |
| GET /tile | tile/resource detail (section 4) |
| GET /quests | offered, active (section 5) |
| GET /incidents | queued incidents if exposed [U] |
| GET /events?since=<tick> | ring buffer of incidents and mental breaks via Harmony hooks |
| GET /changes?since=<tick> | diff since last read |
| GET /all-info | everything above in one document |

/all-info sections: meta (tick, date, version, DLCs, difficulty, storyteller, active mods), colony, colonists, threats, resources, map, tile, quests, incidents, events, dlc (Royalty/Ideology/Biotech/Anomaly/Odyssey only when active).

Size control: ?sections=a,b  ?detail=summary|full  ?format=json|text (text = compact LLM-friendly). ?spoilers=true lifts fair mode.

## 4. Tile resources (GET /tile)

World-tile level (the settlement's tile):
- biome, hilliness, temperature range, rainfall, growing days, rivers, roads, coast, nearby landmarks
- optionally neighbouring tiles' biomes (useful for caravan/quest-destination decisions)

Local map level:
- mineable ore counts by type (steel, components-ore, gold, uranium, etc.) and rough locations/regions
- steam geysers, ancient ruins/structures, wreckage
- fertile soil area vs poor soil, growable cells
- wild plants (harvestable, trees by type), wild animals (species, counts, tameable/dangerous)
- water presence (ponds/rivers), fishing potential [U]
- Fair mode: only report what the player could see (no fogged/unexplored cells).

## 5. Quests (GET /quests)

Wording: the game does not know future quests. A quest is generated when offered. So:
- Offered quests: available, not accepted, with expiry. Primary use case ("which option is best now?").
- Active quests: accepted, in progress, for context.
- Queued incidents: scheduled incidents, only if the game exposes a queue [U].

Per quest: name, giver/faction, description, state, expiry ticks, requirements, risks/hazards, and reward choices (often 3): each option's items, quantities, favor, relations, etc.
Reward choices likely live in a "choice" quest part holding a list of rewards [U]. Confirm exact classes on 1.6 and 1.7 by decompiling before implementing. This is the riskiest part.

Advice context: /all-info bundles colonists + resources + threats + quests so a model can weigh reward options against current needs.

## 6. Requirements

Functional: see endpoints. 
Non-functional:
- N1 bind 127.0.0.1 only, configurable port
- N2 required bearer token, generated on first run, stored in mod settings
- N3 strictly read-only
- N4 snapshot cost target under ~1 ms amortized (measure), interval configurable
- N5 failures never crash/hang the game
- N6 builds for 1.6 (net472, Harmony 2.x) and 1.7 (net10.0, Harmony 3.0)
- N7 no dependencies beyond Harmony and game assemblies

## 7. Test plan

Matrix: {1.6, 1.7} x {base game, all DLCs}.

1. Unit (no game): JSON serialization of all snapshot types incl. empty/null/unicode names; ring buffer overflow/since/order; token auth; snapshot swap under concurrent reader/writer.
2. Integration (in-game): new colony vs screen for /health,/colonists; load 1.6 save on 1.7; dev-mode raid shows in /threats and /events within N ticks; forced mental break appears; quit to menu gives 503 and no exceptions; dev-mode quest generation: offered quest appears with correct reward options; accept it, moves to active; let one expire, disappears.
3. Accuracy: compare endpoints to the save file parsed offline right after a manual save, same tick must agree.
4. Performance/stability: 30+ pawn colony, multiple maps, 1 in-game year, frame-time with mod on/off, memory growth; 50 req/s with no stutter; occupied port leaves game running with a logged error.
5. Security: not reachable from another machine; requests without token rejected.
6. Compatibility: hook target missing on one version disables only that feature.

## 8. Extras (opinions)

- Fair mode default on.
- Timeline logger: JSONL snapshots plus hookable player actions = state->action traces of own play, the dataset needed for a model that plays.
- /changes diffs, optional SSE/WebSocket push later.
- Report active mods in meta so the model knows about custom defs.
- MCP wrapper last, after plain HTTP works. Stay read-only until reading is solid.

## 9. Build order

1. Spike on 1.6 and 1.7: hello-world mod + HttpListener (go/no-go on networking).
2. Dual-target scaffold + /health.
3. Snapshot system, then colonists/threats/resources/map.
4. Decompile and verify quest/event/incident classes on both versions.
5. /tile, /quests, /incidents, /all-info.
6. Timeline logger and /changes.
7. MCP wrapper.

## 10. Open questions

- Threading/sockets under Waylith (read Ludeon's 1.7 Modder Primer; spike will settle it).
- Whether an incident queue is exposed, and what it contains.
- Exact quest reward-choice classes on 1.6 vs 1.7.
- Hook targets for incidents and mental breaks on each version.
- 1.7 is not installed yet; nothing here has been run.
