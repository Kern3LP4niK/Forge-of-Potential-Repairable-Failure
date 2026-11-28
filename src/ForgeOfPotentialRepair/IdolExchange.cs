using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ForgeOfPotentialRepair
{
    internal static class IdolExchange
    {
        private const int ConversionFee = 10;
        private static readonly string[] PromotionMaterials =
        {
            // The game uses Gold as the prefab ID for Bloodgold.
            "Bronze", "Iron", "Silver", "BlackMetal", "BlackMarble", "FlametalNew", "Gold"
        };

        private static readonly MethodInfo RefreshPanel = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");
        private static readonly MethodInfo InCraftTab = AccessTools.Method(typeof(InventoryGui), "InCraftTab");
        private static readonly MethodInfo OpenCraftTab = AccessTools.Method(typeof(InventoryGui), "OnTabCraftPressed");
        private static readonly MethodInfo OpenUpgradeTab = AccessTools.Method(typeof(InventoryGui), "OnTabUpgradePressed");
        private static readonly MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) });
        private static readonly FieldInfo Rows = AccessTools.Field(typeof(InventoryGui), "m_availableRecipes");
        private static readonly MethodInfo RowObject = AccessTools.PropertyGetter(ForgePatches.SelectedRecipeType, "InterfaceElement");
        private static readonly MethodInfo IsCheated = AccessTools.Method(typeof(Player).Assembly.GetType("CheatUtils"),
            "IsCheated", new[] { typeof(ZDO) });
        private static readonly Dictionary<Recipe, bool> Recipes = new Dictionary<Recipe, bool>();
        private static ObjectDB? recipeDatabase;
        private static ExchangeTabBar? tabBar;
        private static bool promotionSelected;
        internal static bool Ready;

        internal static void ApplyPatches(Harmony harmony)
        {
            if (IsCheated == null || InventoryChanged == null)
                throw new InvalidOperationException("The game inventory or item provenance API changed.");
            harmony.Patch(RefreshPanel, prefix: Method(nameof(BeforeRefreshPanel)), finalizer: Method(nameof(AfterRefreshPanel)));
            harmony.Patch(AccessTools.Method(typeof(InventoryGui), "SetupCrafting"), prefix: Method(nameof(SelectRefinementOnOpen)));
            harmony.Patch(AccessTools.Method(typeof(InventoryGui), "Hide"), postfix: Method(nameof(HideExchangeTabs)));
            harmony.Patch(AccessTools.Method(typeof(InventoryGui), "UpdateRecipeList"), prefix: Method(nameof(UseExchangeRecipes)));
            harmony.Patch(AccessTools.Method(typeof(InventoryGui), "AddRecipeToList"), postfix: Method(nameof(NameExchangeRow)));
            harmony.Patch(AccessTools.Method(typeof(InventoryGui), "OnCraftPressed"), prefix: Method(nameof(BeforeExchangePressed)));
            harmony.Patch(AccessTools.Method(typeof(Player), "HaveRequirements", new[] { typeof(Recipe), typeof(bool), typeof(int), typeof(int) }),
                prefix: Method(nameof(CheckExchangeRequirements)));
            Ready = true;
        }

        private static HarmonyMethod Method(string name) => new HarmonyMethod(typeof(IdolExchange), name);

        private static CraftingStation? CurrentForge(Player? player)
        {
            var station = player ? player!.GetCurrentCraftingStation() : null;
            return station && station.m_upgrader && station.m_name == "$piece_upgradestation" ? station : null;
        }

        private static bool TabEnabled => Ready && (Plugin.Settings.IdolPromotion.Value || Plugin.Settings.IdolConversion.Value);

        internal static bool IsExchangeTab(InventoryGui gui, Player player) =>
            TabEnabled && CurrentForge(player) && (bool)InCraftTab.Invoke(gui, null);

        private static void SelectRefinementOnOpen(Button ___m_tabCraft, Button ___m_tabUpgrade)
        {
            if (!TabEnabled || !CurrentForge(Player.m_localPlayer)) return;
            promotionSelected = Enabled(true);
            ___m_tabCraft.interactable = true;
            ___m_tabUpgrade.interactable = false;
        }

        private static void BeforeRefreshPanel(out CraftingStation? __state)
        {
            // Reuse the normal Craft tab without changing the station prefab or persistent state.
            __state = null;
            var station = CurrentForge(Player.m_localPlayer);
            if (!TabEnabled || !station) return;
            if (!Enabled(promotionSelected)) promotionSelected = Enabled(true);
            if (station!.m_hasCraftTab) return;
            station.m_hasCraftTab = true;
            __state = station;
        }

        private static void AfterRefreshPanel(InventoryGui __instance, Button ___m_tabCraft, Button ___m_tabUpgrade,
            CraftingStation? __state, Exception? __exception)
        {
            if (__state) __state!.m_hasCraftTab = false;
            var player = Player.m_localPlayer;
            if (__exception != null || !TabEnabled || !CurrentForge(player))
            {
                HideExchangeTabs();
                return;
            }

            if (tabBar == null || !tabBar.Matches(___m_tabCraft, ___m_tabUpgrade))
            {
                tabBar?.Destroy();
                Canvas.ForceUpdateCanvases();
                tabBar = new ExchangeTabBar(___m_tabCraft, ___m_tabUpgrade,
                    (RectTransform)___m_tabUpgrade.transform.parent, mode => SelectTab(__instance, mode));
            }
            tabBar.Show(Enabled(true), Enabled(false), IsExchangeTab(__instance, player) ? promotionSelected : (bool?)null);
        }

        private static void HideExchangeTabs() => tabBar?.Hide();

        private static void SelectTab(InventoryGui gui, bool? promotion)
        {
            if (!TabEnabled || !CurrentForge(Player.m_localPlayer)) return;
            if (promotion == null)
            {
                OpenUpgradeTab.Invoke(gui, null);
                return;
            }
            if (!Enabled(promotion.Value)) return;
            promotionSelected = promotion.Value;
            OpenCraftTab.Invoke(gui, null);
        }

        private static void UseExchangeRecipes(InventoryGui __instance, ref List<Recipe> __0)
        {
            var player = Player.m_localPlayer;
            if (!IsExchangeTab(__instance, player)) return;
            PrepareRecipes();
            var station = CurrentForge(player);
            var visible = new List<Recipe>();
            foreach (var pair in Recipes)
            {
                if (!IsSelectedCategory(pair.Value)) continue;
                pair.Key.m_craftingStation = station;
                visible.Add(pair.Key);
            }
            __0 = visible;
        }

        private static void PrepareRecipes()
        {
            var database = ObjectDB.instance;
            if (!database || ReferenceEquals(recipeDatabase, database)) return;
            DestroyRecipes();
            recipeDatabase = database;
            for (int tier = 0; tier <= PromotionMaterials.Length; tier++)
            {
                var battle = FindItem(database, $"Upgrader{tier}Weapon");
                var protection = FindItem(database, $"Upgrader{tier}Armor");
                var coins = FindItem(database, "Coins");
                AddRecipe(battle, protection, coins, promotion: false);
                AddRecipe(protection, battle, coins, promotion: false);
                if (tier >= PromotionMaterials.Length) continue;

                var catalyst = FindItem(database, PromotionMaterials[tier]);
                AddRecipe(battle, FindItem(database, $"Upgrader{tier + 1}Weapon"), catalyst, promotion: true);
                AddRecipe(protection, FindItem(database, $"Upgrader{tier + 1}Armor"), catalyst, promotion: true);
            }
            Plugin.Log.LogInfo($"Prepared {Recipes.Count} idol exchange recipes.");
        }

        private static ItemDrop? FindItem(ObjectDB database, string name)
        {
            var prefab = database.GetItemPrefab(name);
            if (prefab && prefab.TryGetComponent<ItemDrop>(out var item)) return item;
            Plugin.Log.LogWarning($"Idol exchange ingredient or result '{name}' is unavailable.");
            return null;
        }

        private static void AddRecipe(ItemDrop? input, ItemDrop? output, ItemDrop? catalyst, bool promotion)
        {
            if (!input || !output || !catalyst) return;
            var recipe = ScriptableObject.CreateInstance<Recipe>();
            recipe.name = $"{Plugin.PluginGuid}.{input!.name}.{output!.name}";
            recipe.m_item = output;
            recipe.m_amount = 1;
            recipe.m_minStationLevel = 1;
            recipe.m_enabled = true;
            recipe.m_resources = new[]
            {
                new Piece.Requirement { m_resItem = input, m_amount = promotion ? 2 : 1, m_upgraderResource = true },
                new Piece.Requirement { m_resItem = catalyst!, m_amount = promotion ? 1 : ConversionFee, m_upgraderResource = true }
            };
            Recipes.Add(recipe, promotion);
        }

        private static bool Enabled(bool promotion) => Ready && (promotion
            ? Plugin.Settings.IdolPromotion.Value : Plugin.Settings.IdolConversion.Value);

        private static bool IsSelectedCategory(bool promotion) => promotionSelected == promotion && Enabled(promotion);

        internal static bool IsExchange(Recipe? recipe) => recipe && Recipes.ContainsKey(recipe!);

        private static void NameExchangeRow(InventoryGui __instance, Recipe __1)
        {
            if (!IsExchange(__1) || Rows?.GetValue(__instance) is not IList rows || rows.Count == 0) return;
            var row = RowObject?.Invoke(rows[rows.Count - 1], null) as GameObject;
            var label = row ? row!.transform.Find("name")?.GetComponent<TMP_Text>() : null;
            if (label) label!.text = $"{Action(__1)}: {label.text}";
        }

        private static string Action(Recipe recipe) => Recipes[recipe] ? "Promote" : "Convert";

        internal static void ShowExchange(Player player, Recipe recipe, TMP_Text title, TMP_Text description, TMP_Text notice, Button button, float craftTimer)
        {
            string action = Action(recipe);
            if (title) title.text = $"{action}: {Name(recipe.m_item)}";
            var inventory = player.GetInventory();
            if (description)
            {
                var input = recipe.m_resources[0];
                var catalyst = recipe.m_resources[1];
                description.text = $"{input.m_amount} × {Name(input.m_resItem)} + {catalyst.m_amount} × {Name(catalyst.m_resItem)}"
                    + $"\n→ 1 × {Name(recipe.m_item)}";
            }
            if (notice)
            {
                notice.gameObject.SetActive(true);
                notice.text = "Guaranteed exchange";
            }
            if (!button) return;
            var label = button.GetComponentInChildren<TMP_Text>();
            if (label) label.text = action;
            var station = CurrentForge(player);
            string? reason = !Enabled(Recipes[recipe]) ? "This exchange is disabled."
                : craftTimer >= 0f ? "Finish the current refinement first."
                : !station || !station!.CheckUsable(player, false) ? "Use the Forge of Potential to exchange idols."
                : !TryPlan(inventory, recipe, station, out _, out string? error) ? error : null;
            button.interactable = reason == null;
            var tooltip = button.GetComponent<UITooltip>();
            if (tooltip) tooltip.m_text = reason ?? string.Empty;
        }

        private static string Name(ItemDrop item) => Localization.instance.Localize(item.m_itemData.m_shared.m_name);

        private static bool CheckExchangeRequirements(Player __instance, Recipe __0, ref bool __result)
        {
            if (!IsExchange(__0)) return true;
            var station = CurrentForge(__instance);
            __result = Enabled(Recipes[__0]) && station && TryPlan(__instance.GetInventory(), __0, station!, out _, out _);
            return false;
        }

        private static bool BeforeExchangePressed(InventoryGui __instance, float ___m_craftTimer)
        {
            var recipe = ForgePatches.GetSelectedRecipe(__instance);
            if (!IsExchange(recipe)) return true;

            var player = Player.m_localPlayer;
            var station = CurrentForge(player);
            if (!player || !station || !IsExchangeTab(__instance, player) || !IsSelectedCategory(Recipes[recipe!])
                || ___m_craftTimer >= 0f || !station!.CheckUsable(player, true)) return false;

            var inventory = player.GetInventory();
            if (!TryPlan(inventory, recipe!, station!, out var plan, out string? error))
            {
                player.Message(MessageHud.MessageType.Center, error);
                return false;
            }

            // All inputs and the output slot are resolved before any mutation or inventory callback.
            plan!.Commit(inventory);
            try
            {
                InventoryChanged.Invoke(inventory, new object[] { true, plan.Cheated && !Achievements.IsCheatedAtAll() });
            }
            catch (Exception exception)
            {
                Plugin.Log.LogWarning("An inventory callback threw after the idol exchange completed. " + exception);
            }
            player.Message(MessageHud.MessageType.Center, $"{Action(recipe!)} complete: {Name(recipe!.m_item)}");
            RefreshPanel.Invoke(__instance, new object[] { false });
            return false;
        }

        private static bool TryPlan(Inventory inventory, Recipe recipe, CraftingStation station, out ExchangePlan? plan, out string? error)
        {
            var input = recipe.m_resources[0];
            var catalyst = recipe.m_resources[1];
            var product = recipe.m_item.m_itemData.Clone();
            product.m_stack = 1;
            product.m_dropPrefab = recipe.m_item.gameObject;
            product.m_worldLevel = Game.m_worldLevel;
            var zdo = station.GetComponent<ZNetView>()?.GetZDO();
            product.m_cheated |= zdo != null && (bool)IsCheated.Invoke(null, new object[] { zdo });
            plan = ExchangePlan.Create(inventory, input.m_resItem.m_itemData, input.m_amount,
                catalyst.m_resItem.m_itemData, catalyst.m_amount, product, out var problem);
            error = problem switch
            {
                ExchangePlan.Problem.MissingIdol => $"Requires {input.m_amount} × {Name(input.m_resItem)}.",
                ExchangePlan.Problem.MissingCatalyst => $"Requires {catalyst.m_amount} × {Name(catalyst.m_resItem)}.",
                ExchangePlan.Problem.NoSpace => "Make room in your inventory for the exchanged idol.",
                _ => null
            };
            return plan != null;
        }

        internal static void CleanUp()
        {
            Ready = false;
            tabBar?.Destroy();
            tabBar = null;
            DestroyRecipes();
        }

        private static void DestroyRecipes()
        {
            foreach (var recipe in Recipes.Keys) UnityEngine.Object.Destroy(recipe);
            Recipes.Clear();
            recipeDatabase = null;
        }
    }
}
