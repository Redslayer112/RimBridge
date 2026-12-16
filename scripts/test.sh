#!/usr/bin/env bash
# Unit tests (no game needed).
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")/../tests/RimBridge.Tests" && dotnet test
