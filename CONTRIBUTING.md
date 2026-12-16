# Contributing

- **Tests need no game:** `dotnet test tests/RimBridge.Tests` (or `scripts/test.sh`). CI runs them on Linux, Windows and macOS.
- **The mod project needs RimWorld's assemblies.** Set `RIMWORLD_DIR` to your install and run `scripts/build.sh`. Do not commit game files, decompiled code (`reference/`), saves or tokens; `.gitignore` covers them.
- **Read the real game API before coding** instead of guessing class names. `scripts/decompile.sh` writes a local reading copy to `reference/` (git-ignored; never share it; see `docs/LEGAL.md`).
- **Rules that must hold:** the bridge is read-only (no endpoint changes game state); fair mode stays on by default and only the player can turn it off in Mod settings; nothing a player could not see in the UI goes in the default output; test-only code stays behind the `RIMBRIDGE_TESTHOOKS` symbol and must never ship (`scripts/build.sh` checks).
- **New collector checklist:** isolate each item with `JsonWriter.Item` so one failure cannot corrupt a section; keep per-frame work small (the capture is time-sliced, see `/perf`); gate anything hidden from the player on `Collectors.Fair`; add the section to `BridgeServer.SectionOrder` and `SnapshotExporter.Descriptions` (a test enforces this) and to `docs/API.md`.
- Try live changes on a throwaway profile (`docs/TESTING.md`), never your real saves.

- **Licensing:** by opening a pull request you agree your contribution is released under the project's MIT licence, and (as for any RimWorld mod) that Ludeon's EULA gives Ludeon a licence to mods built on its game; see `docs/LEGAL.md`. Do not include game files, art, text or decompiled code.

- **Releases:** bump `modVersion` in `mod/RimBridge/About/About.xml` and `BridgeServer.ModVersion` (the release script checks they match), update `CHANGELOG.md`, run `RIMWORLD_DIR=... scripts/release.sh`, then attach `dist/RimBridge-<version>.zip` and its `.sha256` to a GitHub Release. The zip holds only our two DLLs and `About.xml`; the mod is compiled against your game's assemblies, so CI cannot build it.
