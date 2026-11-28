using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

// Run under Valheim's Mono runtime with the actual game, HarmonyX and plugin assemblies.
// The tests exercise managed code and do not start Unity or open a save.
internal sealed class GameChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly Assembly game;
    private readonly Assembly plugin;
    private readonly object settings;
    private readonly Type itemType;
    private readonly Type sharedType;

    internal static void Run(Action<string, Action> test, string gamePath, string pluginPath, string core)
    {
        var folders = new[] { Path.GetDirectoryName(Path.GetFullPath(gamePath))!, Path.GetFullPath(core) };
        ResolveEventHandler resolve = (_, request) => folders
            .Select(folder => Path.Combine(folder, new AssemblyName(request.Name).Name + ".dll"))
            .Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
        AppDomain.CurrentDomain.AssemblyResolve += resolve;
        try
        {
            var suite = new GameChecks(gamePath, pluginPath, core);
            test("the five remaining BepInEx toggles have the requested defaults", suite.Defaults);
            test("promotion and conversion tabs filter their own recipes", suite.ExchangeTabs);
            test("HarmonyX validates the destruction and bad-luck hooks in the shipped method", suite.PatchHooks);
            test("two breaks guarantee a retry only for the same item quality", suite.BadLuck);
            test("the optional cap is relative to normal max quality", suite.Cap);
            test("the glow option changes only the quality supplied to the scaler", suite.Glow);
            test("promotion spends two matching idols and can reuse an emptied slot", suite.Promotion);
            test("conversion spends one idol and ten coins and merges the result", suite.Conversion);
            test("invalid exchange leaves the inventory unchanged", suite.RejectedExchange);
            // A standalone Mono host can inspect and rewrite the IL, but installing the native detour
            // initializes Player and calls Unity's Animator. Keep that diagnostic opt-in for this host.
            if (Environment.GetEnvironmentVariable("FORGE_REPAIR_TEST_PATCH_REGISTRATION") == "1")
                test("HarmonyX installs the refinement, exchange UI and glow patches", suite.PatchRegistration);
            else
                Console.WriteLine("SKIP live patch registration: Unity native calls are unavailable in standalone Mono.");
        }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolve; }
    }

    private GameChecks(string gamePath, string pluginPath, string core)
    {
        game = Assembly.LoadFrom(Path.GetFullPath(gamePath));
        var loader = Assembly.LoadFrom(Path.Combine(core, "BepInEx.dll"));
        plugin = Assembly.LoadFrom(Path.GetFullPath(pluginPath));
        itemType = GameType("ItemDrop+ItemData");
        sharedType = GameType("ItemDrop+ItemData+SharedData");
        string configDirectory = Path.Combine(Path.GetTempPath(), "ForgeRepair-" + Guid.NewGuid());
        loader.GetType("BepInEx.Paths", true)!.GetProperty("BepInExConfigPath", Static)!
            .SetValue(null, Path.Combine(configDirectory, "BepInEx.cfg"));
        var configType = loader.GetType("BepInEx.Configuration.ConfigFile", true)!;
        var config = Activator.CreateInstance(configType, Path.Combine(configDirectory, "ForgeOfPotentialRepair.cfg"), false)!;
        configType.GetProperty("SaveOnConfigSet")!.SetValue(config, false);
        settings = Activator.CreateInstance(ModType("ForgeSettings"), Instance, null, new[] { config }, null)!;
        ModType("Plugin").GetProperty("Settings", Static)!.SetValue(null, settings);
    }

    private void Defaults()
    {
        foreach (string name in new[] { "BadLuckProtection", "IdolPromotion", "IdolConversion" })
            Assert((bool)ReadSetting(name), $"{name} should default to on.");
        foreach (string name in new[] { "RefinementCap", "HideForgeGlow" })
            Assert(!(bool)ReadSetting(name), $"{name} should default to off.");
    }

    private void ExchangeTabs()
    {
        Type exchange = ModType("IdolExchange");
        var ready = exchange.GetField("Ready", Static)!;
        var selected = exchange.GetField("promotionSelected", Static)!;
        ready.SetValue(null, true);
        try
        {
            selected.SetValue(null, true);
            Assert((bool)Call("IdolExchange", "IsSelectedCategory", true)!
                && !(bool)Call("IdolExchange", "IsSelectedCategory", false)!, "Promote showed the wrong recipe category.");
            selected.SetValue(null, false);
            Assert((bool)Call("IdolExchange", "IsSelectedCategory", false)!
                && !(bool)Call("IdolExchange", "IsSelectedCategory", true)!, "Convert showed the wrong recipe category.");
            WriteSetting("IdolConversion", false);
            Assert(!(bool)Call("IdolExchange", "IsSelectedCategory", false)!, "A disabled conversion remained selectable.");
        }
        finally
        {
            WriteSetting("IdolConversion", true);
            ready.SetValue(null, false);
        }
    }

    private void PatchHooks()
    {
        Type gui = GameType("InventoryGui");
        MethodInfo entry = gui.GetMethod("DoCrafting", Instance)!;
        var original = PatchProcessor.GetOriginalInstructions(entry);
        var originalRoll = entry.DeclaringType!.Assembly.GetType("Player")!.GetMethod("GetItemUpgradeChance", Instance)!;
        var patched = ((IEnumerable)Call("ForgePatches", "TranspileCraft", original)!).Cast<CodeInstruction>().ToList();
        Assert((bool)ModType("Plugin").GetField("ProtectionReady", Static)!.GetValue(null)!, "Destruction patch was refused.");
        Assert((bool)ModType("Refinement").GetField("BadLuckReady", Static)!.GetValue(null)!, "Bad-luck patch was refused.");
        Assert(patched.Count(code => code.Calls(originalRoll)) == 1, "The original roll must occur once.");
        var threshold = ModType("Refinement").GetMethod("SuccessChance", Static)!;
        int index = patched.FindIndex(code => code.Calls(threshold));
        Assert(index >= 3 && patched[index - 3].operand is FieldInfo field && field.Name == "m_upgradeChance",
            "The plugin did not patch the comparison threshold.");
        Assert(gui.GetMethod("OnCraftPressed", Instance) != null
            && gui.GetMethod("UpdateRecipeList", Instance) != null
            && GameType("ParticleIntensityScaler").GetField("maxQuality", Instance)?.FieldType == typeof(int),
            "A Forge UI or glow hook changed in this game build.");
    }

    private void PatchRegistration()
    {
        var harmony = new Harmony("local.forgeofpotentialrepair.tests");
        var gui = GameType("InventoryGui");
        try
        {
            harmony.Patch(gui.GetMethod("DoCrafting", Instance),
                prefix: new HarmonyMethod(ModType("ForgePatches"), "BeforeCraft"),
                transpiler: new HarmonyMethod(ModType("ForgePatches"), "TranspileCraft"));
            harmony.Patch(gui.GetMethod("UpdateRecipe", Instance),
                postfix: new HarmonyMethod(ModType("ForgePatches"), "AfterUpdateRecipe"));
            harmony.Patch(gui.GetMethod("CanRepair", Instance),
                postfix: new HarmonyMethod(ModType("ForgePatches"), "AfterCanRepair"));
            Call("IdolExchange", "ApplyPatches", harmony);
            harmony.Patch(GameType("ParticleIntensityScaler").GetMethod("SetQuality", Instance),
                prefix: new HarmonyMethod(ModType("ForgeGlow"), "BeforeSetQuality"));
            Assert((bool)ModType("IdolExchange").GetField("Ready", Static)!.GetValue(null)!, "The exchange patches are unavailable.");
            Assert((bool)Call("IdolExchange", "Enabled", true)! && (bool)Call("IdolExchange", "Enabled", false)!,
                "Both exchange modes should be enabled initially.");
            WriteSetting("IdolPromotion", false);
            Assert(!(bool)Call("IdolExchange", "Enabled", true)! && (bool)Call("IdolExchange", "Enabled", false)!,
                "Disabling promotion affected conversion.");
            WriteSetting("IdolPromotion", true);
            WriteSetting("IdolConversion", false);
            Assert((bool)Call("IdolExchange", "Enabled", true)! && !(bool)Call("IdolExchange", "Enabled", false)!,
                "Disabling conversion affected promotion.");
        }
        finally { harmony.UnpatchSelf(); }
    }

    private void BadLuck()
    {
        var item = NewItem(NewShared("equipment"));
        Set(item, "m_quality", 4);
        Assert(Chance(item) == 0.65f, "Fresh item did not retain its base odds.");
        Call("Refinement", "RecordBreak", item);
        Assert(Chance(item) == 0.65f, "First break should not guarantee success.");
        Call("Refinement", "RecordBreak", item);
        Assert(Chance(item) == 1f, "Second break should guarantee success.");
        WriteSetting("BadLuckProtection", false);
        Assert(Chance(item) == 0.65f, "Disabled protection still changed the chance.");
        WriteSetting("BadLuckProtection", true);
        var loaded = NewItem(Get(item, "m_shared"));
        Set(loaded, "m_quality", 4);
        Set(loaded, "m_customData", Get(item, "m_customData"));
        Assert(Chance(loaded) == 1f, "Restored item data did not retain the guarantee.");
        Set(loaded, "m_quality", 5);
        Assert(Chance(loaded) == 0.65f, "Guarantee leaked into the next quality.");
    }

    private void Cap()
    {
        var shared = NewShared("equipment", 1);
        Set(shared, "m_maxQuality", 4);
        Set(shared, "m_useDurability", true);
        Set(shared, "m_canBeReparied", true);
        var item = NewItem(shared);
        Set(item, "m_quality", 7);
        Assert(Call("ForgePatches", "GetRejection", item) == null, "Default cap blocked refinement.");
        WriteSetting("RefinementCap", true);
        Assert((Call("ForgePatches", "GetRejection", item) as string)?.Contains("quality 7") == true,
            "A quality-four item should cap at seven with three extra levels.");
        Set(item, "m_quality", 6);
        Assert(Call("ForgePatches", "GetRejection", item) == null, "Cap prevented the final allowed upgrade.");
        WriteSetting("RefinementCap", false);
    }

    private void Glow()
    {
        object?[] arguments = { 8, 5 };
        Call("ForgeGlow", "BeforeSetQuality", arguments);
        Assert((int)arguments[0]! == 8, "Default setting changed the glow.");
        WriteSetting("HideForgeGlow", true);
        Call("ForgeGlow", "BeforeSetQuality", arguments);
        Assert((int)arguments[0]! == 5, "Opt-in setting failed to clamp the scaler quality.");
        WriteSetting("HideForgeGlow", false);
    }

    private void Promotion()
    {
        var inventory = NewInventory(3);
        var items = Items(inventory);
        var wood = NewShared("wood battle idol");
        var battle1 = NewItem(wood, 1, 0);
        var battle2 = NewItem(wood, 1, 1);
        var bronze = NewItem(NewShared("bronze"), 2, 2);
        Set(battle2, "m_cheated", true);
        foreach (object item in new[] { battle1, battle2, bronze }) items.Add(item);
        var product = NewItem(NewShared("bronze battle idol"));
        var plan = Plan(inventory, battle1, 2, bronze, 1, product, out var problem);
        Assert(plan != null && problem == "None" && items.Count == 3, "Planning a valid promotion changed the inventory.");
        plan!.GetType().GetMethod("Commit", Instance)!.Invoke(plan, new[] { inventory });
        Assert(items.Count == 2 && !items.Contains(battle1) && !items.Contains(battle2)
            && items.Contains(product) && (int)Get(bronze, "m_stack") == 1, "Promotion charged the wrong amounts.");
        Assert((bool)Get(product, "m_cheated"), "Promotion washed the source item's cheat marker.");
    }

    private void Conversion()
    {
        var inventory = NewInventory(3);
        var items = Items(inventory);
        var battle = NewItem(NewShared("iron battle idol"), 3, 0);
        var coins = NewItem(NewShared("coins", 999), 15, 1);
        var protection = NewItem(NewShared("iron protection idol"), 2, 2);
        foreach (object item in new[] { battle, coins, protection }) items.Add(item);
        var plan = Plan(inventory, battle, 1, coins, 10, NewItem(Get(protection, "m_shared")), out _);
        Assert(plan != null, "A result should be able to join an existing stack in a full inventory.");
        plan!.GetType().GetMethod("Commit", Instance)!.Invoke(plan, new[] { inventory });
        Assert(items.Count == 3 && (int)Get(battle, "m_stack") == 2 && (int)Get(coins, "m_stack") == 5
            && (int)Get(protection, "m_stack") == 3, "Conversion charged the wrong amounts or created an extra stack.");
    }

    private void RejectedExchange()
    {
        var inventory = NewInventory(3);
        var items = Items(inventory);
        var battle = NewItem(NewShared("wood battle idol"), 1, 0);
        var protection = NewItem(NewShared("wood protection idol"), 3, 1);
        var bronze = NewItem(NewShared("bronze"), 2, 2);
        foreach (object item in new[] { battle, protection, bronze }) items.Add(item);
        var product = NewItem(NewShared("bronze battle idol"));
        Assert(Plan(inventory, battle, 2, bronze, 1, product, out var problem) == null && problem == "MissingIdol",
            "Promotion accepted mixed idol types.");
        Set(battle, "m_stack", 3);
        Assert(Plan(inventory, battle, 2, bronze, 3, product, out problem) == null && problem == "MissingCatalyst",
            "A missing catalyst was accepted.");
        Assert(Plan(inventory, battle, 2, bronze, 1, product, out problem) == null && problem == "NoSpace"
            && items.Count == 3 && (int)Get(battle, "m_stack") == 3 && (int)Get(bronze, "m_stack") == 2,
            "A failed exchange changed the inventory.");
    }

    private Type GameType(string name) => game.GetType(name, true)!;
    private Type ModType(string name) => plugin.GetType("ForgeOfPotentialRepair." + name, true)!;
    private object? Call(string type, string method, params object?[] args) => ModType(type).GetMethod(method, Static)!.Invoke(null, args);
    private static object Get(object target, string name) => target.GetType().GetField(name, Instance)!.GetValue(target)!;
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Instance)!.SetValue(target, value);
    private static void Assert(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private float Chance(object item) => (float)Call("Refinement", "SuccessChance", 0.65f, item)!;
    private object ReadSetting(string name) => Setting(name).GetType().GetProperty("Value")!.GetValue(Setting(name))!;
    private void WriteSetting(string name, bool value) => Setting(name).GetType().GetProperty("Value")!.SetValue(Setting(name), value);
    private object Setting(string name) => Get(settings, name);
    private object NewInventory(int width) => Activator.CreateInstance(GameType("Inventory"), "Test", null, width, 1)!;
    private static IList Items(object inventory) => (IList)inventory.GetType().GetMethod("GetAllItems", Type.EmptyTypes)!.Invoke(inventory, null)!;

    private object NewShared(string name, int maxStack = 20)
    {
        var shared = Activator.CreateInstance(sharedType)!;
        Set(shared, "m_name", name);
        Set(shared, "m_maxStackSize", maxStack);
        return shared;
    }

    private object NewItem(object shared, int count = 1, int x = 0)
    {
        var item = Activator.CreateInstance(itemType)!;
        Set(item, "m_shared", shared);
        Set(item, "m_stack", count);
        var gridPositionType = itemType.GetField("m_gridPos", Instance)!.FieldType;
        Set(item, "m_gridPos", Activator.CreateInstance(gridPositionType, x, 0)!);
        return item;
    }

    private object? Plan(object inventory, object idol, int count, object catalyst, int cost, object output, out string problem)
    {
        object?[] args = { inventory, idol, count, catalyst, cost, output, null };
        var plan = Call("ExchangePlan", "Create", args);
        problem = args[6]!.ToString()!;
        return plan;
    }
}
