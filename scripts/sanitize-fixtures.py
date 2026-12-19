#!/usr/bin/env python3
"""
Turns raw RimBridge captures from a live game into fixtures that are safe to publish.

Input : a folder with one <section>.json per endpoint (the full HTTP response, envelope included).
Output: tests/fixtures/real-<game version>/<section>.json (the "data" part only) plus golden-free provenance.
Rules : the shape, numbers, def names and field presence are kept. Replaced: every colonist name (nickname, full name, surname),
        the player's settlement and faction name, and all free-form game prose (descriptions, explanations, message texts).
        The script fails if any original name survives in the output.
Usage : scripts/sanitize-fixtures.py <raw dir> [--extra-names A,B] [--trade-open <trade.json with an open trade window>]
"""
import json, os, re, sys

FREE_TEXT_KEYS = {"description", "explanation", "text", "stale_reason", "reason", "note"}
OUT_BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tests", "fixtures")

DEFAULT_NAMES = {
    "outfits": {"Anything", "Worker", "Soldier", "Nudist", "Slave", "Spacefarer"},
    "drug_policies": {"Social drugs", "No drugs", "Unrestricted", "One drink per day"},
    "food_policies": {"Lavish", "Fine", "Simple", "Paste", "Raw", "Nothing", "Vegetarian", "Carnivore", "Cannibal", "Insect meat"},
    "reading_policies": {"Anything", "Textbooks", "Schematics", "Novels", "Tomes", "Maps", "None"},
    "areas": {"Home", "Build roof", "No roof", "SnowAndSandClear", "Pollution clear"},
}

def load(path): return json.load(open(path, encoding="utf-8"))

def collect_names(raw, extra):
    names = {}
    colonists = raw["colonists"]["data"]
    counters = {"colonist": 0, "slave": 0, "prisoner": 0}
    for i, p in enumerate(colonists, 1):
        kind = p.get("kind", "colonist"); counters[kind] = counters.get(kind, 0) + 1
        names.setdefault(p["name"], {"colonist": "Colonist%02d", "slave": "Slave%02d", "prisoner": "Prisoner%02d"}.get(kind, "Person%02d") % counters[kind])
        for tok in re.split(r"[ ']+", p.get("full_name", "")):
            if len(tok) >= 3 and tok not in names: names[tok] = "Name%02d" % (len(names) + 1)
    for m in raw["maps"]["data"]:
        if m.get("label"): names.setdefault(m["label"], "Home")
        for n in m.get("colonist_names", []): names.setdefault(n, "Colonist??")
    for s in raw["world_map"]["data"].get("player_settlements", []): names.setdefault(s["name"], "Home")
    for n in extra: names.setdefault(n, "Person%02d" % (len(names) + 1))
    animals = raw.get("animals", {}).get("data", {})
    for i, pr in enumerate(animals.get("prisoners", []), 1): names.setdefault(pr["name"], "Prisoner%02d" % i)
    for i, sl in enumerate(animals.get("slaves", []), 1): names.setdefault(sl, "Slave%02d" % i)
    # player-defined policy and area names are free text; the game's default names are kept
    assign = raw.get("assignments", {}).get("data", {})
    for key, defaults in DEFAULT_NAMES.items():
        custom = [x["name"] for x in assign.get(key, []) if x["name"] not in defaults and not re.fullmatch(r"Area \d+", x["name"])]
        for i, n in enumerate(custom, 1): names.setdefault(n, "Custom %s %d" % (key.rstrip("s").replace("_", " "), i))
    # generated world names: factions, their leaders and settlements, relatives of colonists (pawns that are not part of the colony)
    world = raw.get("world", {}).get("data", {})
    for i, f in enumerate(world.get("factions", []), 1):
        if f.get("name"): names.setdefault(f["name"], "Faction%02d" % i)
        if f.get("leader"): names.setdefault(f["leader"], "Leader%02d" % i)
    for i, st in enumerate(raw.get("world_map", {}).get("data", {}).get("settlements", []), 1):
        if st.get("name"): names.setdefault(st["name"], "Settlement%03d" % i)
    for t in ("trade", "trade_open"):
        tr = raw.get(t, {}).get("data", {}).get("trader", {}) if isinstance(raw.get(t), dict) else {}
        if tr.get("faction"): names.setdefault(tr["faction"], "TraderFaction")
        company = (tr.get("name") or "").split(" of ")[0].strip()          # generated company name, for example "<Colour> <Animal> Traders"
        if company and company != tr.get("name"): names.setdefault(company, "Trading Company")
    rel = 0
    for p in colonists:
        for r in p.get("relationships", []):
            if r.get("with") and r["with"] not in names: rel += 1; names[r["with"]] = "Relative%02d" % rel
    # the player's ideoligion name and custom stockpile names are free text as well
    ideo = raw.get("dlc", {}).get("data", {}).get("ideoligion", {}).get("name")
    if ideo: names.setdefault(ideo, "Ideoligion")
    custom = [z["name"] for z in raw.get("logistics", {}).get("data", {}).get("storage", {}).get("stockpiles", []) if not re.fullmatch(r"Stockpile zone \d+", z["name"])]
    for i, n in enumerate(custom, 1): names.setdefault(n, "Custom stockpile %d" % i)
    return names

def scrub(value, key, names, pattern):
    if isinstance(value, dict): return {k: scrub(v, k, names, pattern) for k, v in value.items()}
    if isinstance(value, list): return [scrub(v, key, names, pattern) for v in value]
    if isinstance(value, str):
        if key in FREE_TEXT_KEYS or len(value) > 90: return "[placeholder text]"
        return pattern.sub(lambda m: names[m.group(0)], value)
    return value

def main():
    args = sys.argv[1:]
    if not args: sys.exit(__doc__)
    raw_dir = args[0]; extra = []; trade_open = None
    if "--extra-names" in args: extra = [x for x in args[args.index("--extra-names") + 1].split(",") if x]
    if "--trade-open" in args: trade_open = args[args.index("--trade-open") + 1]
    raw = {f[:-5]: load(os.path.join(raw_dir, f)) for f in os.listdir(raw_dir) if f.endswith(".json")}
    if trade_open: raw["trade_open"] = load(trade_open)
    names = collect_names(raw, extra)
    # whole-word match, longest first, so "Max" does not clip "Maxine"
    pattern = re.compile(r"(?<![A-Za-z0-9])(" + "|".join(re.escape(n) for n in sorted(names, key=len, reverse=True)) + r")(?![A-Za-z0-9])")
    version = raw["health"].get("game_version") or raw["colony"]["data"]["game_version"]
    out = os.path.join(OUT_BASE, "real-" + version.split(" ")[0]); os.makedirs(out, exist_ok=True)
    for f in os.listdir(out):
        if f.endswith(".json"): os.remove(os.path.join(out, f))
    written = []
    for name, doc in sorted(raw.items()):
        if name in ("health", "perf"): continue                    # volatile or not part of the data contract
        data = scrub(doc["data"], name, names, pattern) if isinstance(doc, dict) and "data" in doc else None
        if data is None: continue
        with open(os.path.join(out, name + ".json"), "w", encoding="utf-8") as fh: json.dump(data, fh, ensure_ascii=False, separators=(",", ":"))
        written.append(name)
    env = {k: v for k, v in raw["colony"].items() if k != "data"}
    with open(os.path.join(out, "_envelope.json"), "w") as fh: json.dump(env, fh, indent=1)
    # privacy gate: nothing from the original names may remain, in any file
    leaks = []
    for f in os.listdir(out):
        if not os.path.isfile(os.path.join(out, f)): continue
        text = open(os.path.join(out, f), encoding="utf-8").read()
        for n in names:
            if len(n) >= 3 and re.search(r"(?<![A-Za-z0-9])" + re.escape(n) + r"(?![A-Za-z0-9])", text): leaks.append((f, n))
    if leaks: sys.exit("name leak after sanitizing: %s" % leaks[:10])
    with open(os.path.join(out, "README.md"), "w") as fh:
        fh.write("# Real-data fixtures (%s)\n\nCaptured from a running RimWorld %s with RimBridge on a copy of a late-game colony (all five DLCs). "
                 "The `data` part of each response is stored per section. Colonist, player-settlement and faction names are replaced by placeholders and free-form game text "
                 "is replaced by `[placeholder text]`; shapes, numbers and def names are unchanged. `trade_open.json` is a trade window that was open.\n\n"
                 "Regenerate: `scripts/sanitize-fixtures.py <raw capture dir> --trade-open <trade.json>`. Golden outputs are refreshed with `UPDATE_GOLDEN=1` when the test suites run.\n" % (version, version))
    print("wrote %d fixtures to %s; names replaced: %d; no leaks" % (len(written), os.path.normpath(out), len(names)))

main()
