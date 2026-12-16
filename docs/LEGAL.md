# Legal notes

Compliance summary by the maintainers. Not legal advice. The rules come from the RimWorld End-User Licence Agreement (EULA, [rimworldgame.com/eula](https://rimworldgame.com/eula)); the reviewed text is "last updated April 7, 2022" and is also published through [Epic](https://cdn1.epicgames.com/eulatracking-download/rimworld/en/v1/r1/eef0e74a0525ef36d5df83e7521aeb8c.pdf). The EULA states that updated versions apply on game updates; each release is checked against the current text.

## Status of the project
Unofficial, independent, free community mod. Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon. RimWorld is a trademark of Ludeon Studios.

## EULA requirements for mods
| Requirement (EULA wording, shortened) | Status |
|---|---|
| Display the disclaimer "Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. ..." on or with the mod | Met: README, `About.xml` (shown in the mod list), release notes and this file. |
| "Your Mods must be distributed for free, period." No selling, no charging, no commercial exploitation | Met: free, MIT, no payment of any kind. **MIT note:** the licence permits resale, but the EULA takes precedence for this mod. Redistribution of RimBridge is free of charge and keeps the disclaimer. |
| "Your Mods must not contain any ads or other calls to action of any kind" (including donation requests inside the mod) | Met: the settings window, `About.xml` and log lines contain none. The `About.xml` project link is metadata. The README is outside the mod. |
| Donations only "in connection with your modding efforts generally", never inside the mod or pressured | No donations are accepted. |
| Mods "must only work with the full, registered copy" and are not distributed with the game as a "modded version" | Met: the mod requires the installed game. Only two DLLs and `About.xml` ship; no game files. |
| "Must clearly be presented as community-created content and not as though they were official" | Met: disclaimer and "unofficial" wording. |
| Mods must not "misrepresent what they are or their purpose, or deceive players in any way they wouldn't reasonably appreciate" | Met by disclosure: the settings window, `About.xml` and README state that the mod serves game state on `127.0.0.1`, writes snapshot files to a private folder and hides what the player cannot see while fair mode is on. Fair-mode lifting, file export and file deletion are visible controls. |
| No malware, no harassment, compliance with applicable laws, no private information of third parties | Met: the mod makes no outbound network connections and collects nothing. It reads the player's own game state. |
| Ludeon Marks (logos, game titles): unaltered ("RimWorld", not "rim world"), not used to damage Ludeon, used only with the mod, and no "confusingly similar name or word in any domain name, website name, or other title" | Largely met: "RimWorld" appears unaltered, no logos are used, and the game is named only to state what the mod is for. **Judgement call:** the project name "RimBridge" begins with "Rim". It is not the mark "RimWorld", and "Rim…" names are common among mods, but "confusingly similar" is Ludeon's to interpret. |
| Ludeon can revoke the licence to make and distribute mods if a mod breaches the EULA | Acknowledged; compliance is the only mitigation. |

## Grants made by publishing a mod
- **Derivative Licence.** Creating a mod grants Ludeon an irrevocable, perpetual licence "to use, copy, modify, adapt, distribute, and publicly display" it for any purpose, sublicensable. The author keeps ownership, and the code stays under MIT for everyone else. Contributors grant the same through their pull requests ([CONTRIBUTING.md](../CONTRIBUTING.md)).
- **Suggestions** sent to Ludeon are given freely.

## Use and display of the game
- **Decompiling.** The EULA allows to "'decompile' our game assets and look through our code ... for learning purposes, or to use our resources as a basis or reference for a Mod", and prohibits ripping "these resources out and pass[ing] them around independently"; the use must fit fair dealing or fair use in the user's jurisdiction. `scripts/decompile.sh` writes a local reading copy to `reference/`, which is git-ignored and never committed or shared. The repository contains no decompiled code.
- **Base rule.** "You can't sell, share, or modify any part of the Software" without Ludeon's agreement, except as the EULA allows for mods. The repository and the mod folder contain no game files, art, sound or text. `scripts/build.sh` stages only the two RimBridge DLLs.
- **Promo video (`docs/media`).** The video contains real screenshots of RimWorld taken on a throwaway profile (alert list, trade window, the Schedule tab, the mod's settings window) to show the mod in use. The EULA permits videos of the gameplay and requires that content not imply Ludeon's endorsement; the video states "Unofficial fan mod for RimWorld. Not endorsed by Ludeon." on screen. The player faction is renamed "Demo Colony" and colonist names are generated by the game. The agent chat and install windows are illustrative interfaces drawn for the video. The soundtrack is synthesised.
- **Videos, screenshots, streams.** "Videos of the gameplay" may be made, shared and monetised through advertising, but must not "state or imply that your User Content is endorsed or created by Ludeon". Promotional material for this mod carries the disclaimer. The EULA's own example is that fair use covers screenshots in a review, not products made from the artwork.

## Privacy
No telemetry and no network calls: the server listens on `127.0.0.1` only. The exposed data is the player's own game state, protected by a token and, by default, limited by fair mode. Colonist names are generated by the game. Any service that receives the token or the output (for example an AI service) can see that data.

## Other parties
- **Game platforms** (Steam, GOG, Epic): their own terms apply to the game copy. Steam Workshop terms apply if the mod is published there.
- **Unity:** the mod compiles against the game's `UnityEngine` assemblies from the installation; nothing is redistributed.
- **AI tools:** Claude Code, Codex, "harness" and MCP are named as examples of compatible tools and terms. The project is not affiliated with or endorsed by Anthropic, OpenAI or any other AI vendor.
- **Build and test dependencies** (downloaded by NuGet and npm, not redistributed): `Microsoft.NETFramework.ReferenceAssemblies` (MIT), `xunit` and `xunit.runner.visualstudio` (Apache-2.0), `Microsoft.NET.Test.Sdk` (MIT), `@modelcontextprotocol/server`, `@modelcontextprotocol/client` and `typescript` (Apache-2.0), `zod` and `@types/node` (MIT); transitive npm packages are MIT, Apache-2.0 or ISC. The MCP tarball bundles none of them; npm installs its runtime dependencies (`@modelcontextprotocol/server`, `zod`) from the registry.

## Licence
[MIT](../LICENSE): no warranty, no liability; the EULA conditions above apply to redistribution.
