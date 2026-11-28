# Forge of Potential – Repairable Failure

A client-side Valheim mod that makes the Forge of Potential more predictable. When the Forge would destroy equipment, it leaves it **broken at zero durability**. Take it back to its normal repair station before using or refining it again.

## Behavior

- Applies to weapons, armor, shields and tools accepted by the Forge.
- Preserves the failed item's quality, variant, crafter and custom data.
- Keeps the normal idol cost and failure effects. Bad-luck protection guarantees the next attempt after two breaks on the same item at the same quality.
- Gives no destruction-material refund, because you keep the item.
- Blocks refinement of equipment already at zero durability and prevents repairs at the Forge of Potential.
- Uses normal repair rules elsewhere. Any appropriate crafting station works; the mod does not track a home location.
- Rejects items without durability/repair support and stackable equipment added by other mods.

The mod replaces the **destruction** outcome. The game's separate downgrade outcome remains unchanged if another mod enables it. Mods that change Forge rolls, inventory handling or crafting may conflict; they have not been tested together.

## Configuration

BepInEx creates `config/local.forgeofpotentialrepair.cfg` in your profile on first launch. The new options are independent.

| Setting | Default | Behavior |
| --- | --- | --- |
| `BadLuckProtection` | On | After two breaks at the current quality, repair the item and the next attempt is guaranteed. Progress is stored on the item and starts over at a new quality. The guaranteed attempt still costs an idol. |
| `EnableIdolPromotion` | On | Two identical idols and one unit of the destination tier's material make one idol of the next tier. The idol type stays the same. |
| `EnableIdolConversion` | On | One idol and ten coins make one idol of the opposite type at the same tier. Both directions are available. |
| `EnableRefinementCap` | Off | Limits extra levels above each item's normal max. Set `MaxExtraQualityLevels` to adjust the limit (default 3 when enabled). Existing items keep their quality. |
| `HideForgeGlow` | Off | Hides the quality-driven Forge glow and leaves the item's other effects alone. Re-equip or reload to refresh existing effects after changing the setting. |

**Promote** and **Convert** open separate recipe lists at the Forge. Each tab appears when its exchange is enabled. Exchanges are guaranteed and use materials carried in your inventory. For example, two Wood Battle Idols plus one Bronze make one Bronze Battle Idol. One Bronze Battle Idol plus ten coins makes one Bronze Protection Idol. To change both tier and type, promote first and convert the result.

Promotion follows Wood → Bronze → Iron → Silver → Black Metal → Black Marble → Flametal → Bloodgold. Each step requires the destination tier's material. The mod uses existing items and icons. [Valheim item catalogue](https://valheim-modding.github.io/Jotunn/data/objects/item-list.html)

## Build

Requires a .NET SDK, the .NET Framework 4.7.2 targeting pack, Valheim, and BepInEx 5 with its bundled Harmony. The project references your installed libraries directly; it downloads no packages and includes no game or loader DLLs in its output.

1. Copy `Local.Build.props.example` to `Local.Build.props`.
2. Set `ValheimPath` to the game installation and `BepInExCorePath` to `BepInEx/core` in your game or mod-manager profile.
3. From the project directory, run:

   ```powershell
   .\build.ps1
   ```

The compiled plugin is staged at `dist/ForgeOfPotentialRepair/ForgeOfPotentialRepair.dll`. `Local.Build.props` and build outputs are ignored by Git. See [the release instructions](RELEASING.md) to build the Hexium and Thunderstore ZIPs.

## Install and remove

Close Valheim. In the BepInEx profile you intend to play, create `BepInEx/plugins/ForgeOfPotentialRepair/` and copy the built `ForgeOfPotentialRepair.dll` there. Launch the game through that mod-manager profile, or with your existing BepInEx launcher.

Look in `BepInEx/LogOutput.log` for `Forge of Potential – Repairable Failure loaded`. If the compatibility check cannot recognize the game's destruction branch, the mod blocks Forge refinement and logs the problem. If you tested an earlier build, replace its DLL in the profile. Both versions use the same config file and item data.

Install on each player's client that should receive this behavior. A dedicated-server-only installation does not patch a player's inventory interface. Multiplayer behavior still needs an in-game test.

To remove it, close the game and remove this plugin DLL. Items use ordinary Valheim durability and need no save migration; any already-broken equipment still needs repair. Subsequent Forge attempts use the game's usual rules.

## Verification

Built against the locally installed Valheim **1.0.31**, Steam build **26948984**, and checked offline using the game's Mono runtime and the Testing profile's BepInEx and HarmonyX libraries.

The managed checks exercise the compiled refinement patch, config defaults, and exchange inventory changes. Live Harmony registration and the Forge interface need the game running. The standalone Mono test process cannot initialize Unity's native Animator calls when installing the detours.

Before using valuable equipment, test with a disposable character/world:

1. Refine a weapon, armor piece, shield and tool until each encounters a destruction result. Check that the item remains at its previous quality with zero durability, the idol is spent, and no materials are refunded.
2. Try refining the broken item again. The button should be disabled and no idol should be spent.
3. Try equipping/using it, then repair it at the correct normal station. Verify normal use and refinement are restored. The Forge of Potential must not repair it.
4. After two breaks at the same quality, repair the item and verify that the next refinement succeeds.
5. Open **Promote** and combine two Wooden idols of one type with Bronze. Switch to **Convert** and swap the result for ten coins. Check that each tab shows its own recipes and disappears when disabled. Check that insufficient materials and a full inventory block an exchange unless a stack or slot can hold the result.
6. Turn on the cap and glow options separately. Check the cap stops further attempts at the limit, and re-equip upgraded gear to check the change to its glow.
7. Save, quit and reload with a broken item. Check its quality, durability and bad-luck progress, and check ordinary crafting and repair at other stations.

## Implementation

`InventoryGui.DoCrafting(Player)` removes the original equipment before rolling. A Harmony transpiler redirects the destruction branch to restore the original item at zero durability, then rejoins the normal cost and completion logic. When bad-luck protection applies, the transpiler changes the success threshold and still advances the standard roll.

The matcher checks outcome markers, failure branching, refund code and the shared completion target. A separate prefix guards Forge attempts when that check fails. Exchange recipes are confined to their respective Forge tabs. The exchange plans its inventory changes before spending any ingredients.

References: [BepInEx plugin development](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/2_plugin_start.html), [Harmony transpilers](https://harmony.pardeike.net/articles/patching-transpiler.html), [Valheim 1.0.30 Forge changes](https://www.valheimgame.com/news/patch-1-0-30/), [Valheim 1.0.31](https://www.valheimgame.com/news/hotfix-1-0-31/). The installed game's method bodies were inspected locally to verify the current control flow; they are not redistributed here.
