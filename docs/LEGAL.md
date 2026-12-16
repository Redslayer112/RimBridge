# Legal notes

A plain-language compliance review by the maintainers. **It is not legal advice.** The rules come from the RimWorld End-User Licence Agreement ("EULA", [rimworldgame.com/eula](https://rimworldgame.com/eula)); the copy we checked is *last updated April 7, 2022*, and the same text is published through [Epic](https://cdn1.epicgames.com/eulatracking-download/rimworld/en/v1/r1/eef0e74a0525ef36d5df83e7521aeb8c.pdf). Ludeon may change it (the EULA says new versions apply when you update the game), so re-read it before each release.

## What this project is
An unofficial, independent, free community mod. Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon. RimWorld is a trademark of Ludeon Studios.

## EULA requirements for mods, and where we stand
| Requirement (EULA wording, shortened) | Status |
|---|---|
| Display the disclaimer "Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. ..." on or with the mod | Done: README, `About.xml` (shown in the mod list) and this file. |
| "Your Mods must be distributed for free, period." No selling, no charging, no commercial exploitation | Done: free, MIT, no payment of any kind. **Note on the MIT licence:** MIT lets anyone resell copies, but for this mod the EULA overrides that. If you redistribute RimBridge you must do it free of charge and keep the disclaimer. |
| "Your Mods must not contain any ads or other calls to action of any kind" (including donation requests inside the mod) | Done: the mod's settings window, `About.xml` and log lines contain none (the `About.xml` project link is ordinary metadata). The README is outside the mod. |
| Donations only "in connection with your modding efforts generally", never inside the mod or pressured | We accept none. |
| Mods "must only work with the full, registered copy" and may not be distributed with the game as a "modded version" | Done: needs the installed game; we ship only our two DLLs and `About.xml`, never game files. |
| "Must clearly be presented as community-created content and not as though they were official" | Done: disclaimer and "unofficial" wording. |
| Mods must not "misrepresent what they are or their purpose, or deceive players in any way they wouldn't reasonably appreciate" | Done by disclosure: the settings window, `About.xml` and README state plainly that the mod serves game state on `127.0.0.1`, writes snapshot files to a private folder, and that fair mode hides what the player cannot see. Both the fair-mode lift and the file export are visible switches. |
| No malware, no harassment, comply with applicable laws; no private information of third parties | Done: the mod makes no outbound network connections and collects nothing. It reads the player's own game state. |
| Ludeon Marks (logos, game titles): do not alter them (it is "RimWorld", not "rim world"), do not use them to damage Ludeon, only use them with your mod, and do not use "the Ludeon Marks or any confusingly similar name or word in any domain name, website name, or other title" | Mostly done: we write "RimWorld" unaltered, use no logos, and only name the game to say what the mod is for. **Judgement call:** the project name "RimBridge" starts with "Rim". It is not the mark "RimWorld", and "Rim…" names are common among mods, but the EULA's "confusingly similar" wording is Ludeon's to interpret. |
| Ludeon can revoke the licence to make and distribute mods if a mod breaches the EULA | Understood; nothing to do except comply. |

## Things you grant by publishing a mod
- **Derivative Licence:** by creating a mod you "agree to grant Ludeon a licence to use, copy, modify, adapt, distribute, and publicly display" it for any purpose, irrevocably and forever, and Ludeon may sublicense it. You still own your code and it stays under MIT for everyone else. If you do not want to grant this, do not make mods. Contributors grant the same through their pull requests (see `CONTRIBUTING.md`).
- **Suggestions** you send Ludeon are given to them freely.

## Using and showing the game
- **Decompiling:** the EULA says you are "allowed to 'decompile' our game assets and look through our code ... for learning purposes, or to use our resources as a basis or reference for a Mod. However, you're not allowed to rip these resources out and pass them around independently", and this must fit fair dealing/fair use where you live. `scripts/decompile.sh` writes a local reading copy to `reference/`, which is git-ignored; never commit or share it. This repository contains no decompiled code.
- **The base rule:** you "can't sell, share, or modify any part of the Software" without Ludeon's agreement, except as the EULA allows for mods. So: no game files, art, sound or text in this repository or the mod folder. `scripts/build.sh` refuses to stage anything but our two DLLs.
- **The promo video (`docs/media`)** contains real screenshots of RimWorld taken by us on a throwaway profile (the alert list, a trade window, the mod's settings window), used to show what the mod does. The EULA allows videos of the gameplay and says content must not imply Ludeon's endorsement, so the video carries "Unofficial fan mod for RimWorld. Not endorsed by Ludeon." on screen; the player faction name is changed to "Demo Colony" and colonist names are the game's generated ones. The soundtrack is synthesised by us.
- **Videos, screenshots, streams:** "videos of the gameplay" may be made, shared and monetised through advertising, but must not "state or imply that your User Content is endorsed or created by Ludeon". Promotional material for this mod should carry the disclaimer above and avoid game art as decoration; the EULA's own example is that fair use covers screenshots in a review, not products made from the artwork.

## Privacy
No telemetry and no network calls: the server listens on `127.0.0.1` only. The data it exposes is your own game state, protected by a token and, by default, limited by fair mode (colonist names in the game are fictional, not real people). Anything you give your token to, including an AI service you paste output into, can see that data.

## Other parties
- **Game platforms** (Steam, GOG, Epic): their own terms apply to your copy of the game. If this mod is ever published on the Steam Workshop, the Steam Workshop terms apply too.
- **Unity:** the mod is compiled against the game's `UnityEngine` assemblies from your install; nothing is redistributed.
- **AI tools:** names such as Claude Code or MCP are mentioned only as examples of tools that can read the output. This project is not affiliated with or endorsed by Anthropic or any AI vendor.
- **Build/test dependencies** (downloaded by NuGet, not redistributed): `Microsoft.NETFramework.ReferenceAssemblies` (MIT), `xunit`, `xunit.runner.visualstudio` (Apache-2.0), `Microsoft.NET.Test.Sdk` (MIT). Nothing third-party ships in the mod.

## Licence of this project
[MIT](../LICENSE): no warranty, no liability, with the EULA caveat on selling above.
