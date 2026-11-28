# Releasing Forge of Potential – Repairable Failure

Run `.\package.ps1` from the project on Windows. It builds the DLL in Release mode, checks the manifest and icon, and writes both ZIPs and a SHA-256 checksum file to `dist/`. The packages use the same DLL, icon, player README, and changelog.

For a new version, update `PluginVersion` in `Plugin.cs`, `<Version>` in the project file, `version_number` in `packaging/manifest.json`, and `CHANGELOG.md`. Keep the public package name `Forge_of_Potential_Repairable_Failure` and the publishing team stable on each store so users get updates to the same listing. Leave the existing BepInEx ID `local.forgeofpotentialrepair` in place so the mod can read settings and individual items’ bad-luck progress from test builds. [Thunderstore update rules](https://wiki.thunderstore.io/mods/updating-a-package)

To regenerate the original badge, run `powershell.exe -NoProfile -File .\packaging\New-Icon.ps1`. Edit the player-facing listing in `packaging/README.md`. Both manifests link to the [GitHub repository](https://github.com/Kern3LP4niK/Forge-of-Potential-Repairable-Failure).

## Verify in Valheim

Import one ZIP as a local mod in a test profile with the listed BepInEx pack. Replace any earlier test DLL in that profile. Launch Valheim and look for `Forge of Potential – Repairable Failure loaded` in `BepInEx/LogOutput.log`.

At the Forge, check that an upgrade failure leaves the item at its original quality and zero durability, a repair makes it usable again, and a successful refinement works. Open **Promote** and **Convert** and complete one exchange from each tab. Close the Forge and check that an ordinary crafting station displays its usual tabs. The [full in-game test steps](README.md#verification) cover the other options. The managed checks cover the installed crafting method and inventory logic. The tab layout and clicks need a live client.

## Submit the packages

| Store | ZIP suffix | Listing options |
| --- | --- | --- |
| [Thunderstore](https://thunderstore.io/package/create) | `-thunderstore.zip` | Select your publishing team and the **Valheim** community. Select **Client-side**, **Crafting**, **Tweaks**, **Deep North Update**, and **AI Generated**. The manifest declares `denikson-BepInExPack_Valheim-5.4.2360`. |
| [Hexium](https://valheim.hexium.gg/submit) | `-hexium.zip` | Select your publishing team and **Client** for where it runs. Select **Crafting**, **Quality of Life**, and **Valheim 1.0**. Hexium treats the Valheim loader as implicit. |

The Thunderstore manifest validator works once you sign in and select a team. Both sites render the packaged README as the listing description. [Thunderstore packaging](https://wiki.thunderstore.io/mods/creating-a-package), [Thunderstore manifest validator](https://thunderstore.io/tools/manifest-v1-validator/), [Valheim AI disclosure category](https://old.thunderstore.io/c/valheim/?included_categories=29&ordering=newest&page=1&section=mods), [Hexium packaging](https://hexium.gg/packaging).
