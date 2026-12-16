#!/usr/bin/env bash
# Decompile the game's Assembly-CSharp into ./reference (gitignored; copyrighted, for reading only).
# Usage: scripts/decompile.sh [path to RimWorldLinux_Data/Managed]
set -euo pipefail
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
RW="${RIMWORLD_DIR:-}"
MANAGED="${1:-$RW/RimWorldLinux_Data/Managed}"
[ -f "$MANAGED/Assembly-CSharp.dll" ] || { echo "Set RIMWORLD_DIR (or pass the Managed folder)"; exit 2; }
OUT="$(cd "$(dirname "$0")/.." && pwd)/reference/decomp"
mkdir -p "$OUT"; ilspycmd -p -o "$OUT" "$MANAGED/Assembly-CSharp.dll"; echo "decompiled to $OUT"
