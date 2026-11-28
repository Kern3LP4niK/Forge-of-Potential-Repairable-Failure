# Forge of Potential – Repairable Failure

When an upgrade at Valheim’s **Forge of Potential** would destroy your equipment, it leaves it at zero durability. Keep your item and its quality, repair it at its usual station, and try again. The failed attempt still costs an idol.

## How it works

- **Bad-luck protection.** After two breaks on the same item at the same quality, repair the item and your next attempt is guaranteed. That attempt still costs an idol.
- **Promote.** Exchange two identical idols and one unit of the destination tier’s material for one idol of the next tier. Two Wood Battle Idols and one Bronze make one Bronze Battle Idol, for example.
- **Convert.** Exchange one idol and ten coins for the opposite type at the same tier. The exchange works in both directions.
- **Optional cap and glow.** Limit how far the Forge can take an item above its normal maximum, or hide the refinement glow.

Find the **Promote** and **Convert** tabs at the Forge. Both exchanges are guaranteed and use materials in your inventory. Promotion follows Wood → Bronze → Iron → Silver → Black Metal → Black Marble → Flametal → Bloodgold.

## Installation

Install on the Valheim client with your mod manager, or copy `ForgeOfPotentialRepair.dll` into `BepInEx/plugins` in the profile you play. Requires [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and its bundled Harmony. Install one copy from either store.

If you previously tested **Forge of Potential Repair**, replace the old DLL. Your config filename and the bad-luck progress on your items carry over.

## Configuration

Open `BepInEx/config/local.forgeofpotentialrepair.cfg` in your profile after the first launch.

| Setting | Default | What it changes |
| --- | --- | --- |
| `BadLuckProtection` | On | Guarantees the next attempt after two breaks at the same quality. |
| `EnableIdolPromotion` | On | Shows the **Promote** tab. |
| `EnableIdolConversion` | On | Shows the **Convert** tab. |
| `EnableRefinementCap` | Off | Enables an upgrade limit. `MaxExtraQualityLevels` sets the limit above the item's normal maximum and defaults to 3. |
| `HideForgeGlow` | Off | Hides the quality glow. Re-equip or reload to refresh effects already on screen. |

## Compatibility

Built against Valheim **1.0.31**, Steam build **26948984**. Requires a PC client with BepInEx. Install it on each client that should get the changes. Settings are local to each profile. Mods that also change Forge recipes, odds, or crafting UI may conflict.

If the mod blocks refinement after a game update, check `BepInEx/LogOutput.log` for the compatibility message and include the Valheim version if you report it.

Developed with AI assistance.
