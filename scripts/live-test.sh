#!/usr/bin/env bash
# Launch the game on a THROWAWAY colony with an isolated profile. Never touches the real saves/config.
# Requires a build made with --test-hooks if you want the scenario/quests (RIMBRIDGE_TEST=1).
# Usage: scripts/live-test.sh [game dir]   (stops only the process it started when you press Ctrl-C)
set -euo pipefail
GAME="${1:-${RIMWORLD_DIR:-}}"
[ -n "$GAME" ] && [ -x "$GAME/RimWorldLinux" ] || { echo "RIMWORLD_DIR (or the game folder as argument) must point to the RimWorld installation, for example ~/.steam/steam/steamapps/common/RimWorld"; exit 2; }
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SCRATCH="${RIMBRIDGE_SCRATCH:-$(mktemp -d /tmp/rimbridge-live.XXXXXX)}"
REAL="$HOME/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios"
if pgrep -x RimWorldLinux >/dev/null; then echo "A RimWorld process is already running (maybe yours). Close it first."; exit 1; fi
mkdir -p "$SCRATCH/data/Config" "$SCRATCH/xdg"
printf '<?xml version="1.0" encoding="utf-8"?>\n<ModsConfigData><version>1.6.4633 rev1254</version><activeMods><li>ludeon.rimworld</li><li>redslayer112.rimbridge</li></activeMods><knownExpansions /></ModsConfigData>\n' > "$SCRATCH/data/Config/ModsConfig.xml"
BEFORE="$(stat -c %Y "$REAL/prefs" 2>/dev/null || echo none)"
rm -rf "$GAME/Mods/RimBridge"; cp -r "$ROOT/mod/RimBridge" "$GAME/Mods/RimBridge"
cd "$GAME"
# XDG_CONFIG_HOME keeps Unity's own 'prefs' file out of the real config; -savedatafolder keeps saves/config out.
DISPLAY="${DISPLAY:-:0}" XDG_CONFIG_HOME="$SCRATCH/xdg" RIMBRIDGE_SHOTS="${RIMBRIDGE_SHOTS:-}" RIMBRIDGE_SCRATCH="$SCRATCH" RIMBRIDGE_TEST="${RIMBRIDGE_TEST:-1}" RIMBRIDGE_PORT="${RIMBRIDGE_PORT:-18765}" \
  ./RimWorldLinux -screen-fullscreen 0 -screen-width ${RIMBRIDGE_W:-1280} -screen-height ${RIMBRIDGE_H:-720} $([ -z "${RIMBRIDGE_NO_QUICKTEST:-}" ] && echo -quicktest) \
  -savedatafolder="$SCRATCH/data" -logfile "$SCRATCH/game.log" &
PID=$!; trap 'kill $PID 2>/dev/null || true' EXIT INT TERM
echo "game pid $PID | scratch $SCRATCH | token: $SCRATCH/data/Config/RimBridge/token.txt | port ${RIMBRIDGE_PORT:-18765}"
echo "Note: Options > Run in background must be on; otherwise the bridge goes stale while the window is unfocused."
wait $PID || true
AFTER="$(stat -c %Y "$REAL/prefs" 2>/dev/null || echo none)"
[ "$BEFORE" = "$AFTER" ] && echo "real prefs untouched" || echo "WARNING: real prefs changed"
