using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ForgeOfPotentialRepair;
using HarmonyLib;
using Mono.Cecil;
using CecilInstruction = Mono.Cecil.Cil.Instruction;

internal static class Program
{
    private const string Success = "Upgrader <color=yellow>succeeded</color> on {0} level {1}!";
    private const string Broken = "Upgrader <color=red>BROKE</color> {0} level {1} and was destroyed!";
    private const string Downgrade = "Upgrader <color=orange>FAILED</orange> {0} level {1}, level was reduced!";
    private static readonly FieldInfo UpgradeItem = typeof(Fields).GetField(nameof(Fields.m_craftUpgradeItem))!;
    private static readonly MethodInfo Restore = typeof(Program).GetMethod(nameof(RestoreBrokenItem), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static int passed;

    private static int Main(string[] args)
    {
        try
        {
            Run("valid failure redirects to common cost/effects tail", TestValidPatch);
            Run("separate HarmonyX labels on the same completion instruction are accepted", TestSeparateCompletionLabels);
            Run("missing destruction marker refuses patch", () => Reject(code => code.RemoveAt(9)));
            Run("ambiguous destruction marker refuses patch", () => Reject(code => code.Add(new CodeInstruction(OpCodes.Ldstr, Broken))));
            Run("missing success marker refuses patch", () => Reject(code => code[0].operand = "Changed success message"));
            Run("missing downgrade marker refuses patch", () => Reject(code => code[15].operand = "Changed downgrade message"));
            Run("missing refund field refuses patch", () => Reject(code => code[12].operand = typeof(Fields).GetField(nameof(Fields.m_upgradeChance))));
            Run("different destruction/success joins refuse patch", () => Reject(code => code[14].operand = code[15].labels[0]));
            Run("changed failure branch refuses patch", () => Reject(code => code[8].operand = code[18].labels[0]));
            Run("exception boundary at insertion refuses patch", () => Reject(code => code[9].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock))));
            if (args.Length > 0)
            {
                Run("installed DoCrafting IL matches and retains common tail", () => TestInstalledAssembly(args[0]));
                if (args.Contains("--harmony"))
                    Run("HarmonyX reads the installed DoCrafting method and accepts the patch", () => TestHarmonyInstructions(args[0]));
                int pluginCheck = Array.IndexOf(args, "--plugin-check");
                if (pluginCheck >= 0)
                    GameChecks.Run(Run, args[0], args[pluginCheck + 1], args[pluginCheck + 2]);
            }
            else
            {
                Console.WriteLine("SKIP installed assembly: pass the path to assembly_valheim.dll to validate its IL.");
            }

            Console.WriteLine($"PASS: {passed} tests. Unity gameplay is not executed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"FAIL: {exception}");
            return 1;
        }
    }

    private static void Run(string name, Action test)
    {
        test();
        passed++;
        Console.WriteLine($"PASS {name}");
    }

    private static void TestValidPatch()
    {
        List<CodeInstruction> original = Fixture();
        Snapshot[] before = Capture(original);
        Assert(FailureTranspiler.TryPatch(original, UpgradeItem, Restore, out List<CodeInstruction> patched, out string error), error);
        AssertUnchanged(original, before);
        AssertPatch(original, patched);

        Label destructionLabel = original[9].labels.Single();
        int entry = patched.FindIndex(instruction => instruction.labels.Contains(destructionLabel));
        Assert(entry >= 0 && patched[entry].opcode == OpCodes.Ldarg_0, "The destruction entry label must enter the new helper.");
        Assert(patched.Count(instruction => instruction.labels.Contains(destructionLabel)) == 1, "A label was duplicated.");
        Assert(patched[entry + 1].opcode == OpCodes.Ldfld && Equals(patched[entry + 1].operand, UpgradeItem), "The original ItemData is not loaded.");
        Assert(patched[entry + 2].opcode == OpCodes.Ldarg_1, "The crafting player is not loaded.");
        Assert(patched[entry + 3].Calls(Restore), "The restoration helper is not called.");
        Assert(IsUnconditionalBranch(patched[entry + 4]), "The helper must skip the entire refund/destruction block.");

        // Copying labels must not alias the caller's mutable instruction metadata.
        patched[entry].labels.Clear();
        AssertUnchanged(original, before);
    }

    private static void Reject(Action<List<CodeInstruction>> mutate)
    {
        List<CodeInstruction> original = Fixture();
        mutate(original);
        Snapshot[] before = Capture(original);
        bool result = FailureTranspiler.TryPatch(original, UpgradeItem, Restore, out _, out string error);
        Assert(!result, "An incompatible instruction sequence was accepted.");
        Assert(!string.IsNullOrWhiteSpace(error), "An incompatible sequence needs a diagnostic.");
        AssertUnchanged(original, before);
    }

    private static void TestSeparateCompletionLabels()
    {
        List<CodeInstruction> original = Fixture(separateCompletionLabels: true);
        Assert(!Equals(original[2].operand, original[14].operand), "Expected separate labels for each incoming branch.");
        Snapshot[] before = Capture(original);
        Assert(FailureTranspiler.TryPatch(original, UpgradeItem, Restore, out var patched, out string error), error);
        AssertUnchanged(original, before);
        AssertPatch(original, patched);
    }

    private static void AssertPatch(List<CodeInstruction> original, List<CodeInstruction> patched)
    {
        int oldBreak = FindMarker(original, Broken);
        int oldDowngrade = FindMarker(original, Downgrade);
        int newBreak = FindMarker(patched, Broken);
        int newDowngrade = FindMarker(patched, Downgrade);
        int callIndex = patched.FindIndex(instruction => instruction.Calls(Restore));
        Assert(patched.Count(instruction => instruction.Calls(Restore)) == 1, "Expected exactly one restoration call.");
        Assert(callIndex >= 3 && callIndex + 2 == newBreak, "Helper must immediately precede the old destruction block.");
        Assert(patched.Count == original.Count + 5, "Expected exactly five inserted instructions.");
        Assert(IsUnconditionalBranch(patched[callIndex + 1]), "Restoration must branch out of the destruction block.");
        Assert(Equals(patched[callIndex + 1].operand, original[oldDowngrade - 1].operand), "Restoration must target the original common completion tail.");
        Assert(IsUnconditionalBranch(original[oldDowngrade - 1]), "Fixture has no destruction exit branch.");
        Assert(SameInstructionSequence(original.Take(oldBreak), patched.Take(oldBreak)), "Success and roll instructions changed.");
        Assert(SameInstructionSequence(original.Skip(oldBreak), patched.Skip(newBreak)), "Original failure/downgrade/cost instructions changed.");
        Assert(newDowngrade == oldDowngrade + 5, "Downgrade branch position is unexpected.");
        Label target = (Label)patched[callIndex + 1].operand;
        int oldJoin = original.FindIndex(instruction => instruction.labels.Contains(target));
        int newJoin = patched.FindIndex(instruction => instruction.labels.Contains(target));
        Assert(oldJoin > oldDowngrade && newJoin > newDowngrade, "Common completion target must be after the downgrade branch.");
        Assert(SameInstructionSequence(original.Skip(oldJoin), patched.Skip(newJoin)), "The idol-consumption/effects tail changed.");
    }

    private static bool SameInstructionSequence(IEnumerable<CodeInstruction> first, IEnumerable<CodeInstruction> second)
    {
        CodeInstruction[] left = first.ToArray();
        CodeInstruction[] right = second.ToArray();
        return left.Length == right.Length && left.Zip(right, (a, b) => a.opcode == b.opcode && Equals(a.operand, b.operand)).All(equal => equal);
    }

    private static bool IsUnconditionalBranch(CodeInstruction instruction) => instruction.opcode == OpCodes.Br || instruction.opcode == OpCodes.Br_S;
    private static int FindMarker(List<CodeInstruction> code, string marker) => code.FindIndex(instruction => instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, marker));
    private static Snapshot[] Capture(List<CodeInstruction> code) => code.Select(instruction => new Snapshot(instruction)).ToArray();

    private static void AssertUnchanged(List<CodeInstruction> code, Snapshot[] before)
    {
        Assert(code.Count == before.Length, "Original instruction count changed.");
        for (int i = 0; i < code.Count; i++)
        {
            Assert(code[i].opcode == before[i].Opcode && Equals(code[i].operand, before[i].Operand)
                && code[i].labels.SequenceEqual(before[i].Labels) && code[i].blocks.SequenceEqual(before[i].Blocks), $"Original instruction {i} was mutated.");
        }
    }

    private static List<CodeInstruction> Fixture(bool separateCompletionLabels = false)
    {
        ILGenerator generator = new DynamicMethod("FixtureLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
        Label breakEntry = generator.DefineLabel();
        Label downgradeEntry = generator.DefineLabel();
        Label commonTail = generator.DefineLabel();
        Label destructionTail = separateCompletionLabels ? generator.DefineLabel() : commonTail;
        var code = new List<CodeInstruction>
        {
            new CodeInstruction(OpCodes.Ldstr, Success),
            new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Br, commonTail),
            new CodeInstruction(OpCodes.Ldnull),
            new CodeInstruction(OpCodes.Ldfld, typeof(Fields).GetField(nameof(Fields.m_breakChance))),
            new CodeInstruction(OpCodes.Ldc_R4, 1f),
            new CodeInstruction(OpCodes.Ldc_R4, 0.9f),
            new CodeInstruction(OpCodes.Sub),
            new CodeInstruction(OpCodes.Blt_Un, downgradeEntry),
            new CodeInstruction(OpCodes.Ldstr, Broken),
            new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Ldnull),
            new CodeInstruction(OpCodes.Ldfld, typeof(Fields).GetField(nameof(Fields.m_breakReturnIngreientsAmount))),
            new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Br, destructionTail),
            new CodeInstruction(OpCodes.Ldstr, Downgrade),
            new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Br, commonTail),
            new CodeInstruction(OpCodes.Ldstr, "ConsumeResources and failure effects"),
            new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Ret),
        };
        code[9].labels.Add(breakEntry);
        code[15].labels.Add(downgradeEntry);
        code[18].labels.Add(commonTail);
        if (separateCompletionLabels) code[18].labels.Add(destructionTail);
        return code;
    }

    private static void TestInstalledAssembly(string assemblyPath)
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        MethodDefinition method = assembly.MainModule.Types.Single(type => type.Name == "InventoryGui").Methods.Single(candidate => candidate.Name == "DoCrafting");
        Assert(method.Body.ExceptionHandlers.Count == 0, "The installed method now has exception handlers; the test converter must be updated.");
        List<CodeInstruction> original = ConvertInstructions(method);
        Snapshot[] before = Capture(original);
        Assert(FailureTranspiler.TryPatch(original, UpgradeItem, Restore, out List<CodeInstruction> patched, out string error), error);
        AssertUnchanged(original, before);
        AssertPatch(original, patched);
        Assert(original.Any(instruction => instruction.operand is MethodReference reference && reference.Name == "ConsumeResources"), "Actual method did not contain resource consumption.");
        Console.WriteLine($"  Inspected {method.FullName}; module MVID {assembly.MainModule.Mvid}; {original.Count} instructions.");
    }

    private static void TestHarmonyInstructions(string assemblyPath)
    {
        string managed = Path.GetDirectoryName(Path.GetFullPath(assemblyPath))!;
        ResolveEventHandler resolve = (_, request) =>
        {
            string candidate = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
        };
        AppDomain.CurrentDomain.AssemblyResolve += resolve;
        try
        {
            var game = Assembly.LoadFrom(Path.GetFullPath(assemblyPath));
            var gui = game.GetType("InventoryGui", throwOnError: true)!;
            var method = gui.GetMethod("DoCrafting", BindingFlags.Instance | BindingFlags.NonPublic)!;
            List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(method);
            int downgrade = FindMarker(original, Downgrade);
            int success = FindMarker(original, Success);
            int broken = FindMarker(original, Broken);
            int exit = original.FindLastIndex(broken, broken - success, IsUnconditionalBranch);
            Console.WriteLine($"  HarmonyX markers success={success}, broken={broken}, downgrade={downgrade}; exit labels {original[exit]}, {original[downgrade - 1]}");
            var item = gui.GetField("m_craftUpgradeItem", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(FailureTranspiler.TryPatch(original, item, Restore, out List<CodeInstruction> patched, out string error), error);
            AssertPatch(original, patched);
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= resolve;
        }
    }

    private static List<CodeInstruction> ConvertInstructions(MethodDefinition method)
    {
        Dictionary<string, OpCode> opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(OpCode))
            .Select(field => (OpCode)field.GetValue(null)!)
            .ToDictionary(opcode => opcode.Name!, opcode => opcode);
        ILGenerator generator = new DynamicMethod("ImportedLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
        var instructions = method.Body.Instructions.ToDictionary(instruction => instruction,
            instruction => new CodeInstruction(opcodes[instruction.OpCode.Name]));

        // Match HarmonyX's representation: each branch receives a fresh label, even at a shared destination.
        Label LabelForBranch(CecilInstruction target)
        {
            Label label = generator.DefineLabel();
            instructions[target].labels.Add(label);
            return label;
        }

        foreach (CecilInstruction instruction in method.Body.Instructions)
        {
            instructions[instruction].operand = instruction.Operand switch
            {
                CecilInstruction target => LabelForBranch(target),
                CecilInstruction[] many => many.Select(LabelForBranch).ToArray(),
                FieldReference field => (object?)typeof(Fields).GetField(field.Name) ?? field,
                _ => instruction.Operand,
            };
        }
        return method.Body.Instructions.Select(instruction => instructions[instruction]).ToList();
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void RestoreBrokenItem(object item, object player) { }

    private sealed class Snapshot
    {
        internal readonly OpCode Opcode;
        internal readonly object? Operand;
        internal readonly Label[] Labels;
        internal readonly ExceptionBlock[] Blocks;

        internal Snapshot(CodeInstruction instruction)
        {
            Opcode = instruction.opcode;
            Operand = instruction.operand;
            Labels = instruction.labels.ToArray();
            Blocks = instruction.blocks.ToArray();
        }
    }

    private sealed class Fields
    {
        // Reflection-only stand-ins allow IL validation without loading Unity or game types.
        public object? m_craftUpgradeItem = null;
        public float m_upgradeChance = 0f;
        public float m_breakChance = 0f;
        public float m_breakReturnIngreientsAmount = 0f;
    }
}
