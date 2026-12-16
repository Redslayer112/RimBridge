# Contributing

- **Tests need no game:** `dotnet test tests/RimBridge.Tests` or `scripts/test.sh`. CI runs them on Linux, Windows and macOS. MCP server tests: `cd mcp && npm ci && npm test`.
- **The mod project needs RimWorld's assemblies.** Set `RIMWORLD_DIR` to the installation folder and run `scripts/build.sh`. Game files, decompiled code (`reference/`), saves and tokens are never committed; `.gitignore` covers them.
- **Game API.** Real class names come from the game's assemblies, not from guesses. `scripts/decompile.sh` writes a local reading copy to `reference/` (git-ignored, never shared; see [docs/LEGAL.md](docs/LEGAL.md)).
- **Rules that hold for every change:**
  - The bridge is read-only: no endpoint changes game state.
  - Fair mode is on by default and only the player can turn it off in the mod settings.
  - Nothing a player cannot see in the game UI appears in the default output.
  - Test-only code stays behind the `RIMBRIDGE_TESTHOOKS` symbol and never ships; `scripts/build.sh` checks.
- **New collector checklist:**
  - Isolate each item with `JsonWriter.Item` so one failure cannot corrupt a section.
  - Keep per-frame work small: the capture is time-sliced (see `/perf`).
  - Gate anything hidden from the player on `Collectors.Fair`.
  - Add the section to `BridgeServer.SectionOrder` and `SnapshotExporter.Descriptions` (a test enforces this), to `docs/API.md` and to the MCP tools if relevant.
- **Live tests** run on a throwaway profile ([docs/TESTING.md](docs/TESTING.md)), never on real saves.
- **Licensing.** A pull request is released under the project's MIT licence. As for any RimWorld mod, Ludeon's EULA grants Ludeon a licence to mods built on its game ([docs/LEGAL.md](docs/LEGAL.md)). Game files, art, text and decompiled code are not accepted.
- **Releases.** Bump `modVersion` in `mod/RimBridge/About/About.xml`, `BridgeServer.ModVersion` and `mcp/package.json` (the release script checks they match), update `CHANGELOG.md`, run `RIMWORLD_DIR=... scripts/release.sh`, then attach the zip, the MCP tarball and their `.sha256` files to a GitHub release. The mod is compiled against the game's assemblies, so CI cannot build it.
