# Legal notes

This is a plain-language summary by the maintainers, **not legal advice**. Read the RimWorld end-user licence agreement (EULA) and Ludeon's modding rules yourself before publishing or monetising anything. Sources we could find: the RimWorld EULA text as published with the game ([Epic copy](https://cdn1.epicgames.com/eulatracking-download/rimworld/en/v1/r1/eef0e74a0525ef36d5df83e7521aeb8c.pdf)) and the [Ludeon forums](https://ludeon.com/forums/).

## What this project is
An unofficial, independent fan mod. It is not affiliated with or endorsed by Ludeon Studios. Portions of the materials used to create this mod are trademarks and/or copyrighted works of Ludeon Studios Inc.; all rights reserved by Ludeon. This mod is not official and is not endorsed by Ludeon. RimWorld is a trademark of Ludeon Studios.

## What the repository contains and does not contain
- **No game assets:** no art, sounds, text or data files from RimWorld.
- **No game code:** the mod is compiled against the game's assemblies, which are referenced from your own install and never copied into the repository or the mod folder (`scripts/build.sh` refuses to stage anything but the two RimBridge DLLs).
- **No decompiled code:** `scripts/decompile.sh` writes a local reading copy to `reference/`, which is git-ignored. Do not commit or share it. Whether decompiling your own copy for reference is acceptable under the EULA is your responsibility to check; the repository does not require it to build or run.
- **No logos or titles** of Ludeon or RimWorld beyond naming the game in plain text.

## Money
RimBridge is free (MIT). The EULA excerpts we found restrict commercial exploitation of mods (for example advertising in the mod) and say donations may not be tied to a specific product or pressure users. This project asks for nothing.

## Your data and privacy
No telemetry and no network calls to anyone: the server listens on `127.0.0.1` only. The data it exposes is your own game state, protected by a token and, by default, limited by fair mode. Anything you give your token to (including an AI service you paste output into) can see that data.

## Third-party components
- Shipped: none. The two DLLs are our own code.
- Build/test only: `Microsoft.NETFramework.ReferenceAssemblies` (MIT), `xunit`, `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk` (Apache-2.0 / MIT). They are downloaded by NuGet at build time and not redistributed here.

## Licence of this project
[MIT](../LICENSE): use, modify and redistribute freely; no warranty and no liability.
