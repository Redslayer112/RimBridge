#!/usr/bin/env bash
# Publish the GitHub release for the version in mod/RimBridge/About/About.xml.
# Usage: scripts/publish.sh [--dry-run]
# Only this machine can build the mod (the DLL needs the game's assemblies), so the assets are built here and uploaded with gh.
# Every published release is then re-verified independently by .github/workflows/release-verify.yml.
# Checks first: clean tree, HEAD pushed to origin/main, CI green on HEAD, consistent versions, release build without test hooks.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
DRY=0; [ "${1:-}" = "--dry-run" ] && DRY=1
VERSION="$(sed -n 's:.*<modVersion>\(.*\)</modVersion>.*:\1:p' mod/RimBridge/About/About.xml)"
TAG="v$VERSION"
REPO="${GITHUB_REPOSITORY:-}"
fail() { echo "publish: $*" >&2; exit 1; }
# gh occasionally loses its connection; retry a failed call a few times before giving up
ghr() { local i; for i in 1 2 3 4 5 6; do if gh "$@"; then return 0; fi; sleep 6; done; return 1; }

[ -n "$REPO" ] || REPO="$(ghr repo view --json nameWithOwner -q .nameWithOwner)" || fail "cannot reach GitHub"
python3 scripts/check-versions.py "$VERSION" >/dev/null || { python3 scripts/check-versions.py "$VERSION"; fail "versions are inconsistent"; }
[ -z "$(git status --porcelain)" ] || fail "the working tree has uncommitted changes"
[ "$(git rev-parse --abbrev-ref HEAD)" = "main" ] || fail "not on main"
git fetch -q origin main
SHA="$(git rev-parse HEAD)"
[ "$SHA" = "$(git rev-parse origin/main)" ] || fail "HEAD is not the same commit as origin/main (push or pull first)"
ghr release list --repo "$REPO" --json tagName -q ".[].tagName" > "$ROOT/dist.tags" 2>/dev/null || fail "cannot list releases"
grep -qx "$TAG" "$ROOT/dist.tags" && { rm -f "$ROOT/dist.tags"; fail "release $TAG already exists"; }; rm -f "$ROOT/dist.tags"
CI="$(ghr run list --repo "$REPO" --commit "$SHA" --json status,conclusion,workflowName -q '[.[] | select(.workflowName=="tests")] | map(.status + ":" + .conclusion) | join(",")')"
[ -n "$CI" ] && ! echo "$CI" | tr ',' '\n' | grep -qv '^completed:success$' || fail "CI is not green on $SHA (runs: ${CI:-none})"

scripts/release.sh
python3 scripts/check-no-hooks.py mod/RimBridge/1.6/Assemblies/RimBridge.dll mod/RimBridge/1.6/Assemblies/RimBridge.Core.dll
cp docs/media/rimbridge-intro.mp4 dist/rimbridge-intro.mp4
cp docs/AGENT_INSTALL.md dist/AGENT_INSTALL.md
( cd dist && sha256sum AGENT_INSTALL.md > AGENT_INSTALL.md.sha256 )

NOTES="dist/release-notes.md"
python3 - "$VERSION" > "$NOTES" <<'PY'
import re, sys
v = sys.argv[1]
log = open("CHANGELOG.md", encoding="utf-8").read()
m = re.search(rf"^## {re.escape(v)}\b[^\n]*\n(.*?)(?=^## |\Z)", log, re.M | re.S)
body = m.group(1).strip() if m else ""
print(f"""# RimBridge {v} (beta)

Free RimWorld mod that lets an AI agent (Claude Code, Codex or another harness) read the live colony. Fair mode is on by default and limits the agent to what the player can see in the game. The mod is read-only and never changes the game.

## Getting started
- **One command:** install the MCP server (`npm install -g ./rimbridge-mcp.tgz`), then run `rimbridge-mcp init --install-mod`. It installs the mod, verifies its checksum and registers the server with Claude Code and Codex.
- **Hands-off:** give an AI agent the link `https://github.com/Redslayer112/RimBridge/releases/latest/download/AGENT_INSTALL.md` and ask it to install RimBridge. The guide is a release asset with a SHA-256 file, so it cannot change after publication.
- **Manual:** unzip `RimBridge.zip` into the RimWorld `Mods` folder and enable RimBridge in the mod list. See the [README](https://github.com/Redslayer112/RimBridge#getting-started).

## Files
- `RimBridge.zip`: the mod (About.xml and two DLLs, no game files). SHA-256 in `RimBridge.zip.sha256`.
- `rimbridge-mcp.tgz`: the MCP server for agents (Node.js 20 or newer). SHA-256 in `rimbridge-mcp.tgz.sha256`.
- `AGENT_INSTALL.md`: the installation guide for AI agents. SHA-256 in `AGENT_INSTALL.md.sha256`.
- `rimbridge-intro.mp4`: the intro video.

## Changes in {v}
{body}

## Limits (beta)
See [docs/STATUS.md](https://github.com/Redslayer112/RimBridge/blob/main/docs/STATUS.md) for what is verified and what is not.

Unofficial fan mod. Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.""")
PY
echo "---- release notes ($NOTES)"; cat "$NOTES"; echo "----"
ASSETS=(dist/RimBridge.zip dist/RimBridge.zip.sha256 dist/rimbridge-mcp.tgz dist/rimbridge-mcp.tgz.sha256 dist/AGENT_INSTALL.md dist/AGENT_INSTALL.md.sha256 dist/rimbridge-intro.mp4)
if [ "$DRY" = 1 ]; then echo "dry run: would create $TAG on $SHA in $REPO with: ${ASSETS[*]}"; exit 0; fi
ghr release create "$TAG" --repo "$REPO" --target "$SHA" --title "RimBridge $VERSION (beta)" --latest --notes-file "$NOTES" "${ASSETS[@]}"
echo "published $TAG; .github/workflows/release-verify.yml now re-checks the published assets"
