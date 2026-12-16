# Environments and compatibility

What is **tested** (marked ✅) is what actually ran. Everything else is analysis from how the code and the game work, and is marked as expected or unknown. Reports from other setups are very welcome.

## Game versions
| Version | Status | Notes |
|---|---|---|
| RimWorld 1.6 (Unity, Mono, net472) | ✅ built and tested live (1.6.4633) | The mod folder is `1.6/Assemblies`. |
| 1.5 and older | not supported | The code uses 1.6 APIs (`PlanetTile`, Odyssey/Anomaly flags). |
| 1.7 (Waylith engine, .NET 10, Harmony 3) | unknown | `RimBridge.Core` already builds for net10.0. Open questions: does the 1.6 DLL load through the compatibility shim, do the Unity-specific bits (settings window, `Application.runInBackground`) still exist, and does `HttpListener` behave (see Windows below). Plan: shared source, a second build into `1.7/Assemblies`. |

## Operating systems
| Environment | Status | Reasoning |
|---|---|---|
| Linux native (GOG/Steam), Unity Mono | ✅ tested | Fully exercised, including permissions (mode 600/700) and the export folder in `$XDG_RUNTIME_DIR`. |
| Steam Deck / SteamOS (native Linux build) | expected to work | Same runtime. `$XDG_RUNTIME_DIR` exists, so the export folder works unchanged. |
| Windows 10/11 | expected to work | RimWorld 1.6 runs on Mono, whose `HttpListener` is managed code and does not need the admin-only URL reservation that Windows' own HTTP.sys does. Binding to 127.0.0.1 normally does not raise a firewall prompt. File permission hardening is skipped on Windows (the profile and `%TEMP%` are already per-user). **Risk:** unverified; a `TcpListener` fallback is the planned fix if `HttpListener` misbehaves. |
| macOS | expected to work | Mono runtime, `chmod` through libc like Linux, `$TMPDIR` is per-user. Unverified, including Apple Silicon builds. |
| Linux via Proton/Wine (Windows build) | expected to work with one tweak | Wine shares the host's loopback, so the HTTP API is reachable from the host. The default export folder lands inside the Wine prefix; set `RIMBRIDGE_EXPORT_DIR` to a host path (for example `Z:\tmp\rimbridge`). |
| WSL / containers / remote machines | by design: no direct access | The server binds loopback only and there is no option to listen on the LAN. Use an SSH tunnel or run the AI tool on the same machine. |
| Headless / dedicated server | untested | The game needs a window; Unity batch mode has not been tried. |

## Game setups
- **Other mods:** modded defs flow through as labels and def names. Each item is isolated, so a mod that breaks one alert, thought or trade entry drops only that item. Heavy mods raise per-frame cost; check `/perf`.
- **Languages:** labels are translated by the game; def names (`defName`) are stable and language-independent. Prefer them in tools.
- **Two game instances at once:** the second one cannot bind the same port (it logs and runs without HTTP) and would share the export folder. Give each its own `RIMBRIDGE_PORT` and `RIMBRIDGE_EXPORT_DIR`.
- **Multiple colonies / caravans:** `/maps` lists all loaded maps and `/world_map` lists caravans; detailed sections follow the home map only.
- **Saves from other versions or mod lists:** the bridge only reads live state, so any save the game can load works.

## AI clients
- **Anything that reads files** (Claude Code, scripts, editors): read the markdown files in the export folder; start with `health.md`.
- **Anything that can call HTTP** (curl, scripts, MCP servers): `Authorization: Bearer <token>`; `?format=md` for compact text.
- **MCP:** a wrapper is planned, not built yet.
- **Web pages cannot call it:** the token header forces a CORS preflight that the server never answers.

## Build and CI environments
- The Core library and tests build on Linux, Windows and macOS (.NET 10 SDK); CI runs all three. The server tests use `HttpListener`, which on Windows needs admin rights; GitHub's runners have them, an ordinary user shell may not.
- The mod project needs a RimWorld install (its assemblies are referenced, never copied). Set `RIMWORLD_DIR`. The helper scripts are bash (Linux/macOS/WSL); on Windows run the `dotnet build` command inside `scripts/build.sh` by hand.
