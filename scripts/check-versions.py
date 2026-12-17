#!/usr/bin/env python3
"""Fails unless every component carries the same version and the changelog has a section for it.
Optional argument: an expected version (for example the release tag without the leading v)."""
import json, re, sys, pathlib

root = pathlib.Path(__file__).resolve().parent.parent
def grab(path, pattern):
    m = re.search(pattern, (root / path).read_text(encoding="utf-8"))
    return m.group(1) if m else None

versions = {
    "mod/RimBridge/About/About.xml (modVersion)": grab("mod/RimBridge/About/About.xml", r"<modVersion>\s*([^<\s]+)\s*</modVersion>"),
    "src/RimBridge.Core/BridgeServer.cs (ModVersion)": grab("src/RimBridge.Core/BridgeServer.cs", r'ModVersion\s*=\s*"([^"]+)"'),
    "mcp/package.json": json.loads((root / "mcp/package.json").read_text())["version"],
    "mcp/package-lock.json": json.loads((root / "mcp/package-lock.json").read_text())["version"],
    "mcp/src/server.ts (VERSION)": grab("mcp/src/server.ts", r"VERSION\s*=\s*'([^']+)'"),
}
if len(sys.argv) > 1:
    versions["expected"] = sys.argv[1].lstrip("v")
distinct = set(versions.values())
for k, v in versions.items():
    print(f"{v or 'MISSING':>10}  {k}")
ok = len(distinct) == 1 and None not in distinct
if ok:
    v = distinct.pop()
    if not re.search(rf"^## {re.escape(v)}\b", (root / "CHANGELOG.md").read_text(encoding="utf-8"), re.M):
        print(f"CHANGELOG.md has no section '## {v}'"); ok = False
print("versions consistent" if ok else "VERSION MISMATCH")
sys.exit(0 if ok else 1)
