# RimBridge HTTP API (v0.8.1)

GET only. `Authorization: Bearer <token>` required on every request (token file: `<save data>/Config/RimBridge/token.txt`).
Default `127.0.0.1:8765` (`port.txt` next to the token, or env `RIMBRIDGE_PORT`).
Every success body is `{"tick","game_version","snapshot_age_ms","fair_mode","stale","stale_reason"?,"errors"?,"section_tick"?,"data":...}`.
`503` = no game loaded (main menu, loading, or no snapshot captured yet). `/health` always answers.
`stale: true` = the game is loaded but not updating (window unfocused with Run in background off). The game is effectively frozen, so the last snapshot is still accurate; it is served, not refused. Each section reports the game tick and the wall-clock age it was captured at (`section_tick`, `section_age_ms`; maps of both in /all-info), because the tick does not advance while paused and, because slow sections refresh every 30-60 s.
Add `?format=md` to any section or /snapshot for compact markdown. Null fields are omitted everywhere.
Detailed sections describe the player's **home map**, not wherever the camera is. `/maps` lists every loaded map.

| Endpoint | Refresh | Contents |
|---|---|---|
| /health | live | ok, mod_version, port, backend (`httplistener` or `tcp`), capture_mode (`live`, `paused`, `idle`), game_loaded, stale, fair_mode, tick, snapshot_age_ms |
| /colony | 1 s | tick, days, paused, storyteller, difficulty, DLC flags, active mod ids, population, wealth (`threat_points_now` only with fair mode off) |
| /world | 1 s | time (hour, day, season, year, sky glow, is_night), factions (relation, goodwill, tech level, leader, hostile_to, allied_with) |
| /colonists | 1 s | per person (`kind` is `colonist` = free colonist, `slave` = enslaved and working, `prisoner` = captive and not working; prisoners carry `prisoner.mode` and `prisoner.resistance`; `/colony` reports `population` for free colonists and `slaves` and `prisoners` separately): location, injuries (each with `bleeding`, `permanent` for scars/chronic conditions, `needs_treatment` for wounds a doctor can tend now), mood_thoughts (the Needs-tab buffs/debuffs, e.g. "Slept in the cold" -3), health, injuries, capacities, needs/mood, job, skills (compact: "Crafting":"5 Major"), traits, backstories, `work` (Work tab: `manual_priorities`, `priorities` as work type to priority, `cannot_do`), `schedule` (Schedule tab as hour runs, for example `Sleep 0-5, Anything 6-21, Sleep 22-23`) and `schedule_now`, gear, relationships, ideo/title |
| /threats | 1 s | visible hostiles grouped by faction/kind (letters are in /message_log) |
| /resources | 1 s | top 25 counted (stored) resources (+ how many more types), rough nutrition days |
| /power | 1 s | generation/consumption/net W, by kind, each generator, batteries, nets, game conditions |
| /farms | 1 s | growing zones (crop, cells, plants, growth, fertility, yield), hydroponics, crop totals |
| /infrastructure | 1 s | buildings by def, beds, turrets, zones, rooms count, research (current, progress, `available` with label, cost and tech level, `available_now` def names, `finished_projects` labels) |
| /animals | 1 s | colony animals by species and `training` per animal (learned skills, skills that can still be learned, master, allowed area) |
| /map | 1 s | biome, size, season, outdoor temp, weather, world-tile hilliness/temperature/rainfall/roads/rivers |
| /environment | 30 s | temperatures_by_place (Outdoors, Bedroom 1, ... with size, owners, beds, centre), outdoor spread, terrain + affordances, water bodies, pollution |
| /tile | 30 s | visible ore (counts per type and `ore_veins`: connected patches with type, cells, distance from the colony and compass direction; only cells the player can see in fair mode), geysers, trees, harvestable plants, wild animals, soil classes |
| /access | 30 s | home area, per-colonist allowed area, reachable / unreachable / forbidden counts for ore, trees, plants, items |
| /growth | 60 s | per crop: fertility growth factor stats, temperature_factor_now, coarse 10x10 grid, best areas, rich-soil patches |
| /growth/grid?crop=Plant_Rice | 60 s | full map grid, one line per row (legend in /growth) |
| /maps | 1 s | every loaded map: label, home/temporary/pocket, world tile, biome, colonists, visible hostiles |
| /world_map | 1 s | what the in-game world map shows: `settlements_by_faction` (count and nearest distance for ALL settlements), the nearest 60 settlements (relation, tile, distance), player bases, caravans, sites |
| /alerts | 1 s | the game's own alert list (label, priority, explanation), as the player sees it on the right of the screen |
| /message_log | 1 s | last 40 letters/messages with their full text ("Hen died of malnutrition") |
| /trade | 1 s | `window_open`; while a trade window is open: trader, what the player can buy and sell with unit prices; plus orbital traders contactable now |
| /quests | 1 s | offered + active quests: description, expiry, factions, requirements, reward choices (`threat_points`, `challenge_rating`, `tags` only with fair mode off) |
| /incidents | 1 s | `{"available":false}` in fair mode (queued incidents are future events); the queue only with fair mode off |
| /assignments | 3 s | Assign tab: outfit, drug, food and reading policies (with the number of colonists using each), allowed areas, and per colonist the policy names, allowed area and response to threats |
| /bills | 3 s | workbenches with production bills: recipe, repeat mode (`RepeatCount`, `TargetCount`, `Forever`), amount, suspended or paused state, ingredient radius, skill range |
| /rooms | 5 s | rooms (role, cells, temperature, impressiveness, beauty, cleanliness, space and wealth with the game's quality words, prison cell flag, owners, `furniture` counts without wiring and animal beds) and humanlike beds (owners, medical, prisoners, slaves, room role and impressiveness); animal sleeping spots are only counted |
| /conditions | 1 s | active game conditions of the map and the world (def, label, hours left or permanent), season, day of season, year. The game has no forecast and upcoming weather is a future event, so none is reported |
| /dlc | 3 s | `biotech`, `ideology`, `royalty` flags; xenotypes with active genes, mechanitors (bandwidth, controlled mechs), colony mechs; the ideoligion (memes, precepts, roles); titles, favor, permits and psylink level |
| /logistics | 8 s | defense (turrets by type, traps, walls and barricades), storage (stockpile zones and shelves with priority, filter summary and stored stacks), backlogs (items to haul, filth, repairs, blueprints, frames, designations by type) and food spoilage |
| /perf | live | timing stats (ms) for capture, each section, slow scans, growth step, whole frame, export, HTTP requests: last, avg, p95, max of the last 120 samples |
| /events?since=<tick> | polled | ring buffer of letters and mental breaks |
| /snapshot?sections=a,b | mixed | the chosen sections (default: all, except /growth/grid) from one consistent snapshot in one document. `/all-info` is the old name and remains as a deprecated alias |

Fair mode rule: report only what the player can currently know from the UI: colony map cells that are not fogged, the world map, offered/active quests. Never future events (queued incidents, storyteller points) or hidden internals. Fogged ore/animals/soil/water, and enclosed unrevealed cavities (including their room count), are excluded.
Fair mode: on by default. Only the player can turn it off (Options > Mod settings > RimBridge); no request can change it.
