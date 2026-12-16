#!/usr/bin/env bash
# Build the player-facing release assets in dist/: RimBridge.zip (the mod) and rimbridge-mcp.tgz (the MCP server), each with a .sha256 file.
# The zip holds only the mod folder: About.xml and the two RimBridge DLLs. No game files.
# Needs RIMWORLD_DIR (the mod is compiled against the game's assemblies, which are NOT copied into the zip).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
VERSION="$(sed -n 's:.*<modVersion>\(.*\)</modVersion>.*:\1:p' mod/RimBridge/About/About.xml)"
CODEVER="$(sed -n 's:.*ModVersion = "\(.*\)";.*:\1:p' src/RimBridge.Core/BridgeServer.cs)"
[ -n "$VERSION" ] && [ "$VERSION" = "$CODEVER" ] || { echo "version mismatch: About.xml='$VERSION' BridgeServer.ModVersion='$CODEVER'"; exit 1; }
scripts/build.sh            # release build; fails if the DLL contains test hooks
rm -rf dist; mkdir -p dist   # start clean: no stale artifacts from older versions
python3 - "$VERSION" <<'PY'
import sys, zipfile, os, hashlib
v = sys.argv[1]; src = "mod/RimBridge"; out = f"dist/RimBridge-{v}.zip"
allowed = {"RimBridge/About/About.xml", "RimBridge/1.6/Assemblies/RimBridge.dll", "RimBridge/1.6/Assemblies/RimBridge.Core.dll"}
found = set()
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for dp, _, fs in os.walk(src):
        for f in sorted(fs):
            p = os.path.join(dp, f); arc = os.path.join("RimBridge", os.path.relpath(p, src)).replace(os.sep, "/")
            if arc not in allowed: sys.exit(f"refusing to package unexpected file: {arc}")
            zi = zipfile.ZipInfo(arc, date_time=(2026, 1, 1, 0, 0, 0)); zi.compress_type = zipfile.ZIP_DEFLATED; zi.external_attr = 0o644 << 16
            z.writestr(zi, open(p, "rb").read()); found.add(arc)
missing = allowed - found
if missing: sys.exit(f"missing from package: {missing}")
h = hashlib.sha256(open(out, "rb").read()).hexdigest()
open(out + ".sha256", "w").write(f"{h}  RimBridge-{v}.zip\n")
print(f"built {out} ({os.path.getsize(out)} bytes)\nsha256 {h}")
PY
# MCP server tarball (installable without cloning): needs Node/npm
MCPVER="$(node -p "require('./mcp/package.json').version")"
[ "$MCPVER" = "$VERSION" ] || { echo "version mismatch: mcp/package.json='$MCPVER' About.xml='$VERSION'"; exit 1; }
( cd mcp && npm ci --no-audit --no-fund >/dev/null && npm test >/dev/null && npm pack --pack-destination ../dist >/dev/null )

# Version-free asset names: the documented links (releases/latest/download/<name>) never go stale. The version lives in the tag and inside the files.
mv "dist/RimBridge-$VERSION.zip" dist/RimBridge.zip
mv "dist/rimbridge-mcp-$VERSION.tgz" dist/rimbridge-mcp.tgz
rm -f "dist/RimBridge-$VERSION.zip.sha256"
( cd dist && sha256sum RimBridge.zip > RimBridge.zip.sha256 && sha256sum rimbridge-mcp.tgz > rimbridge-mcp.tgz.sha256 && echo "built dist/RimBridge.zip and dist/rimbridge-mcp.tgz (version $VERSION)" && cat RimBridge.zip.sha256 rimbridge-mcp.tgz.sha256 )
echo "next: gh release create v$VERSION dist/RimBridge.zip dist/RimBridge.zip.sha256 dist/rimbridge-mcp.tgz dist/rimbridge-mcp.tgz.sha256 --title 'RimBridge $VERSION' --notes-file <notes>"
