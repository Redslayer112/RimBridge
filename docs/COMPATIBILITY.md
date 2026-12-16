# Environments and compatibility

Entries marked ✅ are tested. All other entries are expectations derived from the code and the runtime, or unknown.

## Game versions
| Version | Status | Notes |
|---|---|---|
| RimWorld 1.6 (Unity, Mono, net472) | ✅ tested live (1.6.4633) | Mod folder: `1.6/Assemblies`. |
| 1.5 and older | not supported | The code uses 1.6 APIs (`PlanetTile`, Odyssey and Anomaly flags). |
| 1.7 (Waylith engine, .NET 10, Harmony 3) | unknown | `RimBridge.Core` builds for net10.0. Open points: loading of the 1.6 DLL through the compatibility shim, availability of the Unity-specific parts (settings window, `Application.runInBackground`) and `HttpListener` behaviour (see Windows). Approach: shared source, a second build into `1.7/Assemblies`. The built-in TCP server removes the `HttpListener` dependency for the networking part. |

## Operating systems
| Environment | Status | Basis |
|---|---|---|
| Linux native (GOG, Steam), Unity Mono | ✅ tested | Full exercise, including file permissions (mode 600/700) and the export folder in `$XDG_RUNTIME_DIR`. |
| Steam Deck / SteamOS (native Linux build) | expected to work | Same runtime. `$XDG_RUNTIME_DIR` exists, so the export folder works unchanged. |
| Windows 10/11 | expected to work | RimWorld 1.6 runs on Mono. Mono's `HttpListener` is managed code and does not need the administrator-only URL reservation that Windows' HTTP.sys requires. Binding to 127.0.0.1 normally raises no firewall prompt. File permission hardening is skipped on Windows (profile and `%TEMP%` are per-user). Not verified in-game. A built-in `TcpListener` HTTP server takes over automatically when `HttpListener` cannot start (verified on Linux/Mono; the CI suite exercises both transports on Windows). |
| macOS | expected to work | Mono runtime, `chmod` through libc as on Linux, per-user `$TMPDIR`. Not verified, including Apple Silicon builds. |
| Linux via Proton/Wine (Windows build) | expected to work with one setting | Wine shares the host loopback, so the HTTP API is reachable from the host. The default export folder is inside the Wine prefix; `RIMBRIDGE_EXPORT_DIR` set to a host path (for example `Z:\tmp\rimbridge`) moves it. |
| WSL, containers, remote machines | no direct access by design | The server binds loopback only and has no LAN option. An SSH tunnel or an AI tool on the same machine is required. |
| Headless / dedicated server | untested | The game requires a window; Unity batch mode is untried. |

## Game setups
- **Other mods:** modded defs appear as labels and def names. Each item is isolated, so a mod that breaks one alert, thought or trade entry drops only that item. Heavy mods raise the per-frame cost; `/perf` reports it.
- **Languages:** labels are translated by the game; `defName` values are stable and language-independent and suit tools better.
- **Two game instances at once:** the second instance cannot bind the same port (it logs the failure and runs without HTTP) and shares the export folder. Each instance needs its own `RIMBRIDGE_PORT` and `RIMBRIDGE_EXPORT_DIR`.
- **Multiple colonies and caravans:** `/maps` lists all loaded maps and `/world_map` lists caravans. Detailed sections follow the home map only.
- **Saves from other versions or mod lists:** only live state is read; any save the game can load works.

## AI clients
- **Agent harnesses with MCP support** (Claude Code, Codex and others): the `rimbridge-mcp` server ([mcp/README.md](../mcp/README.md)).
- **Anything that reads files:** the markdown files in the export folder; `health.md` is the entry point.
- **Anything that calls HTTP:** `Authorization: Bearer <token>`; `?format=md` for compact text.
- **Web pages:** cannot call the API. The token header forces a CORS preflight that the server never answers.

## Build and CI environments
- The core library and its tests build on Linux, Windows and macOS (.NET 10 SDK); CI runs all three. The server tests use `HttpListener`, which requires administrator rights on Windows. GitHub's runners have them; an ordinary user shell may not.
- The mod project requires a RimWorld installation: its assemblies are referenced and never copied. `RIMWORLD_DIR` points to it. The helper scripts are bash (Linux, macOS, WSL); on Windows the `dotnet build` command inside `scripts/build.sh` runs directly.
- The MCP server builds and tests on Node 20, 22 and 24 (Linux and Windows in CI).
