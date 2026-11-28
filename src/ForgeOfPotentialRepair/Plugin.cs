using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ForgeOfPotentialRepair
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("valheim.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "local.forgeofpotentialrepair";
        public const string PluginName = "Forge of Potential – Repairable Failure";
        public const string PluginVersion = "0.2.2";

        private Harmony? harmony;
        internal static ManualLogSource Log { get; private set; } = null!;
        internal static ForgeSettings Settings { get; private set; } = null!;
        internal static bool ProtectionReady;

        private void Awake()
        {
            Log = Logger;
            Settings = new ForgeSettings(Config);
            harmony = new Harmony(PluginGuid);
            try
            {
                var crafting = AccessTools.Method(typeof(InventoryGui), "DoCrafting", new[] { typeof(Player) });
                // Install the guard first so a failed transpiler cannot silently expose items to destruction.
                harmony.Patch(crafting, prefix: new HarmonyMethod(typeof(ForgePatches), nameof(ForgePatches.BeforeCraft)));
                harmony.Patch(crafting, transpiler: new HarmonyMethod(typeof(ForgePatches), nameof(ForgePatches.TranspileCraft)));
                harmony.Patch(AccessTools.Method(typeof(InventoryGui), "UpdateRecipe"),
                    postfix: new HarmonyMethod(typeof(ForgePatches), nameof(ForgePatches.AfterUpdateRecipe)));
                harmony.Patch(AccessTools.Method(typeof(InventoryGui), "CanRepair"),
                    postfix: new HarmonyMethod(typeof(ForgePatches), nameof(ForgePatches.AfterCanRepair)));
                Logger.LogInfo(ProtectionReady
                    ? $"{PluginName} loaded. Destruction results leave equipment at zero durability."
                    : "Forge refinement is blocked because the compatibility check failed.");
            }
            catch (Exception exception)
            {
                ProtectionReady = false;
                Logger.LogError("Could not initialize Forge protection. Do not use the Forge until this is resolved. " + exception);
            }

            try { IdolExchange.ApplyPatches(harmony); }
            catch (Exception exception) { Logger.LogError("Idol exchanges could not be initialized. " + exception); }

            try
            {
                harmony.Patch(AccessTools.Method(typeof(ParticleIntensityScaler), "SetQuality", new[] { typeof(int) }),
                    prefix: new HarmonyMethod(typeof(ForgeGlow), nameof(ForgeGlow.BeforeSetQuality)));
            }
            catch (Exception exception) { Logger.LogError("The Forge glow setting could not be initialized. " + exception); }
        }

        private void OnDestroy()
        {
            ProtectionReady = false;
            harmony?.UnpatchSelf();
            IdolExchange.CleanUp();
        }
    }

    internal static class ForgePatches
    {
        private static readonly FieldInfo? UpgradeItem = AccessTools.Field(typeof(InventoryGui), "m_craftUpgradeItem");
        private static readonly FieldInfo? CraftRecipe = AccessTools.Field(typeof(InventoryGui), "m_craftRecipe");
        private static readonly FieldInfo? SelectedRecipe = AccessTools.Field(typeof(InventoryGui), "m_selectedRecipe");
        internal static readonly Type? SelectedRecipeType = SelectedRecipe?.FieldType;
        private static readonly MethodInfo? SelectedItemGetter = SelectedRecipeType == null
            ? null : AccessTools.PropertyGetter(SelectedRecipeType, "ItemData");
        private static readonly MethodInfo? SelectedRecipeGetter = SelectedRecipeType == null
            ? null : AccessTools.PropertyGetter(SelectedRecipeType, "Recipe");

        internal static Recipe? GetSelectedRecipe(InventoryGui gui)
        {
            var pair = SelectedRecipe?.GetValue(gui);
            return pair == null ? null : SelectedRecipeGetter?.Invoke(pair, null) as Recipe;
        }

        internal static bool BeforeCraft(InventoryGui __instance, Player __0)
        {
            // Exchange recipes are completed in their own click handler and never enter the refinement roll.
            if (IdolExchange.IsExchange(CraftRecipe?.GetValue(__instance) as Recipe)) return false;
            if (!AtPotentialForge(__0)) return true;
            var item = UpgradeItem?.GetValue(__instance) as ItemDrop.ItemData;
            string? rejection = GetRejection(item);
            if (rejection == null) return true;
            __0.Message(MessageHud.MessageType.Center, rejection);
            return false;
        }

        internal static IEnumerable<CodeInstruction> TranspileCraft(IEnumerable<CodeInstruction> instructions)
        {
            Plugin.ProtectionReady = false;
            Refinement.BadLuckReady = false;
            bool matched = FailureTranspiler.TryPatch(instructions.ToList(), UpgradeItem,
                AccessTools.Method(typeof(ForgePatches), nameof(RestoreBrokenItem)), out var patched, out string error);
            Plugin.ProtectionReady = matched;
            if (!matched) Plugin.Log.LogError(error + " Forge refinement has been blocked; ordinary crafting is unaffected.");
            else
            {
                Refinement.BadLuckReady = Refinement.TryPatchChance(patched, UpgradeItem);
                if (!Refinement.BadLuckReady) Plugin.Log.LogWarning("Bad-luck protection is unavailable because the refinement chance comparison changed.");
            }
            return patched;
        }

        internal static void RestoreBrokenItem(ItemDrop.ItemData item, Player player)
        {
            // Vanilla already unequipped and removed this exact instance before deciding the outcome.
            // Reinserting it preserves quality, crafter, variant, custom data and existing cheat markers.
            var inventory = player.GetInventory();
            item.m_durability = 0f;
            Refinement.RecordBreak(item);
            if (!inventory.ContainsItem(item)
                && !TryRestoreToInventory(inventory, item, useOriginalSlot: true)
                && !TryRestoreToInventory(inventory, item, useOriginalSlot: false))
            {
                // Another mod may have filled the vacated slot during an inventory callback.
                // Drop the intact item data at the player instead of losing it or issuing material refunds.
                var drop = ItemDrop.DropItem(item, item.m_stack,
                    player.transform.position + Vector3.up, Quaternion.identity);
                if (!drop) throw new InvalidOperationException("Could not restore the broken Forge item.");
                Plugin.Log.LogWarning("Inventory filled during refinement; the broken item was dropped at the player.");
                player.Message(MessageHud.MessageType.Center, "Refinement failed. Your equipment broke and was dropped at your feet. Repair it at its usual crafting station.");
                return;
            }

            player.Message(MessageHud.MessageType.Center,
                "Refinement failed. Your equipment is at zero durability. Repair it at its usual crafting station.");
        }

        private static bool TryRestoreToInventory(Inventory inventory, ItemDrop.ItemData item, bool useOriginalSlot)
        {
            try
            {
                return useOriginalSlot ? inventory.AddItem(item, item.m_gridPos) : inventory.AddItem(item);
            }
            catch (Exception exception)
            {
                Plugin.Log.LogWarning("An inventory hook threw while restoring the broken item. " + exception);
                // AddItem invokes inventory callbacks after inserting the item.
                return inventory.ContainsItem(item);
            }
        }

        internal static void AfterUpdateRecipe(InventoryGui __instance, Player __0,
            TMP_Text ___m_itemCraftType, TMP_Text ___m_recipeName, TMP_Text ___m_recipeDecription,
            Button ___m_craftButton, float ___m_craftTimer)
        {
            if (!AtPotentialForge(__0)) return;
            var pair = SelectedRecipe?.GetValue(__instance);
            if (pair == null || SelectedItemGetter == null) return;
            var recipe = SelectedRecipeGetter?.Invoke(pair, null) as Recipe;
            if (IdolExchange.IsExchange(recipe))
            {
                IdolExchange.ShowExchange(__0, recipe!, ___m_recipeName, ___m_recipeDecription, ___m_itemCraftType,
                    ___m_craftButton, ___m_craftTimer);
                return;
            }
            var item = SelectedItemGetter.Invoke(pair, null) as ItemDrop.ItemData;
            string? rejection = GetRejection(item);
            if (___m_itemCraftType)
                ___m_itemCraftType.text = rejection ?? "A destruction roll leaves the equipment at zero durability. Repair it at its usual crafting station before trying again.";
            if (rejection != null && ___m_craftButton)
            {
                ___m_craftButton.interactable = false;
                var tooltip = ___m_craftButton.GetComponent<UITooltip>();
                if (tooltip) tooltip.m_text = rejection;
            }
        }

        internal static void AfterCanRepair(ref bool __result)
        {
            if (AtPotentialForge(Player.m_localPlayer)) __result = false;
        }

        private static bool AtPotentialForge(Player player)
        {
            if (!player) return false;
            var station = player.GetCurrentCraftingStation();
            return station && station.m_upgrader;
        }

        private static string? GetRejection(ItemDrop.ItemData? item)
        {
            if (!Plugin.ProtectionReady) return "Forge refinement is blocked. Check the BepInEx log for details.";
            if (item?.m_shared == null) return "Select equipment to refine.";
            if (!item.m_shared.m_useDurability || !item.m_shared.m_canBeReparied
                || item.m_shared.m_maxStackSize != 1 || item.m_stack != 1)
                return "This equipment does not support safe break-and-repair refinement.";
            if (item.m_durability <= 0f) return "Repair this equipment at its usual crafting station before refining it again.";
            if (item.m_quality == int.MaxValue) return "This item cannot gain another quality level.";
            if (Plugin.Settings.RefinementCap.Value)
            {
                long max = (long)item.m_shared.m_maxQuality + Plugin.Settings.ExtraQualityLevels.Value;
                if (item.m_quality >= max) return $"This item has reached the refinement cap (quality {max}).";
            }
            return null;
        }
    }
}
