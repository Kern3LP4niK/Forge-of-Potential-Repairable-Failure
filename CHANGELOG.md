# Changelog

## 0.2.2

- Name the mod Forge of Potential – Repairable Failure and prepare packages for Hexium and Thunderstore.
- Keep the existing plugin ID, config filename and bad-luck progress from test builds.

## 0.2.1

- Remove the custom upgrade preview and its setting. The Forge uses the game's recipe details.
- Split idol exchanges into separate Promote and Convert tabs. Each tab follows its own config toggle.

## 0.2.0

- Preview the selected upgrade's cost, odds, stat changes, and bad-luck progress.
- Guarantee the next attempt after two breaks on the same item at the same quality.
- Add a Forge Idols tab for 2-to-1 next-tier promotion with a tier material and 1-to-1 same-tier conversion with ten coins.
- Add an optional cap on extra quality levels and an optional setting to hide the Forge's refinement glow. Both default to off.
- Give each new feature a separate BepInEx config toggle.

## 0.1.1

- Recognize the common completion instruction when HarmonyX gives each incoming branch a separate label. This fixes blocked refinement on Valheim 1.0.31 with r2modman.
- Log which part of the compatibility check failed if the game code changes again.

## 0.1.0

- Keep equipment at zero durability when the Forge of Potential would destroy it.
- Preserve the original failed item's quality and metadata; suppress destruction refunds.
- Require repair before another refinement and prevent repair at the Forge of Potential.
- Explain the new penalty in the crafting interface.
- Block Forge attempts if the supported destruction branch cannot be recognized.
- Build from local game and BepInEx references without package downloads.
