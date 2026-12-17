#!/usr/bin/env bash
# Build RimBridge for RimWorld 1.6 and stage it into mod/RimBridge/1.6/Assemblies.
# Usage: scripts/build.sh [--test-hooks] [--game-managed <path to RimWorldLinux_Data/Managed>]   (or set RIMWORLD_DIR)
# --test-hooks compiles the throwaway-colony scenario (RIMBRIDGE_TEST=1). Never ship a build made with it.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
EXTRA=()
while [ $# -gt 0 ]; do
  case "$1" in
    --test-hooks) EXTRA+=("-p:RimBridgeTestHooks=true") ;;
    --game-managed) shift; EXTRA+=("-p:GameManaged=$1") ;;
    *) echo "unknown arg $1"; exit 2 ;;
  esac; shift
done
dotnet build -c Release "$ROOT/src/RimBridge/RimBridge.csproj" "${EXTRA[@]}"
OUT="$ROOT/mod/RimBridge/1.6/Assemblies"; mkdir -p "$OUT"
cp "$ROOT"/src/RimBridge/bin/1.6/RimBridge.dll "$ROOT"/src/RimBridge/bin/1.6/RimBridge.Core.dll "$OUT/"
# Only the two RimBridge DLLs ship; game assemblies are never copied into the mod.
test "$(ls "$OUT" | wc -l)" -eq 2 || { echo "unexpected files in $OUT"; exit 1; }
# A release build must not contain the test-only hooks (they can load saves and spawn things).
if [ "${#EXTRA[@]}" -eq 0 ] || ! printf '%s\n' "${EXTRA[@]}" | grep -q "RimBridgeTestHooks"; then
  python3 "$ROOT/scripts/check-no-hooks.py" "$OUT/RimBridge.dll" "$OUT/RimBridge.Core.dll" || { echo "ERROR: release DLL contains test hooks"; exit 1; }
  echo "release build verified: no test hooks"
else
  echo "WARNING: this build contains TEST HOOKS. Never ship it."
fi
echo "staged: $OUT"
