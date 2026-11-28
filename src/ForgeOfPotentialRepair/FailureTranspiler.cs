using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ForgeOfPotentialRepair
{
    // Validate control flow before changing it. No offsets, local indices, or RNG replacement.
    internal static class FailureTranspiler
    {
        internal static bool TryPatch(IList<CodeInstruction> original, FieldInfo? upgradeItemField,
            MethodInfo? restoreItemMethod, out List<CodeInstruction> patched, out string error)
        {
            patched = original.Select(instruction => new CodeInstruction(instruction)).ToList();
            error = "Could not locate the Forge outcome markers or restoration method.";
            int success = FindUniqueLog(original, "Upgrader <color=yellow>succeeded</color>");
            int broken = FindUniqueLog(original, "Upgrader <color=red>BROKE</color>");
            int downgrade = FindUniqueLog(original, "Upgrader <color=orange>FAILED</orange>");
            if (success < 0 || broken <= success || downgrade <= broken || upgradeItemField == null || restoreItemMethod == null)
                return false;

            var breakFields = Enumerable.Range(success + 1, broken - success - 1)
                .Where(i => LoadsField(original[i], "m_breakChance")).ToList();
            error = "Could not locate the Forge break check or destruction exit.";
            if (breakFields.Count != 1 || !IsBranch(original[downgrade - 1], out Label completion))
                return false;

            // Both success and destruction must join the same completion code, which consumes idols.
            int breakField = breakFields[0];
            int successExit = breakField - 1;
            while (successExit > success && !IsUnconditionalBranch(original[successExit])) successExit--;
            error = "The Forge success and destruction branches do not reach the same completion instruction.";
            if (!IsBranch(original[successExit], out Label successCompletion))
                return false;
            // HarmonyX can assign distinct labels to incoming branches at the same instruction.
            int join = FindUniqueTarget(original, completion);
            if (join <= downgrade || join != FindUniqueTarget(original, successCompletion))
                return false;
            error = "Could not locate the material refund inside the Forge destruction branch.";
            if (!original.Skip(broken).Take(downgrade - broken)
                    .Any(i => LoadsField(i, "m_breakReturnIngreientsAmount")))
                return false;

            // A failed break check must enter the unchanged downgrade branch.
            error = "The Forge break check does not lead to the expected downgrade branch.";
            var comparison = original[broken - 1];
            if (comparison.opcode.FlowControl != FlowControl.Cond_Branch || !(comparison.operand is Label failedBreak)
                || !original[downgrade].labels.Contains(failedBreak))
                return false;
            if (original.Skip(successExit + 1).Take(broken - successExit - 1)
                .Any(i => i.opcode.FlowControl == FlowControl.Branch ||
                    (i.opcode.FlowControl == FlowControl.Cond_Branch && !ReferenceEquals(i, comparison))))
                return false;

            // Do not bypass another patch's exception regions or external entry into refund code.
            error = "The Forge destruction branch has an exception boundary or an unexpected incoming jump.";
            if (original.Skip(broken).Take(downgrade - broken).Any(i => i.blocks.Count != 0))
                return false;
            var interiorLabels = new HashSet<Label>(original.Skip(broken + 1)
                .Take(downgrade - broken - 1).SelectMany(i => i.labels));
            for (int i = 0; i < original.Count; i++)
            {
                if (i >= broken && i < downgrade) continue;
                if (original[i].operand is Label target && interiorLabels.Contains(target)) return false;
                if (original[i].operand is Label[] targets && targets.Any(interiorLabels.Contains)) return false;
            }

            var entry = new CodeInstruction(OpCodes.Ldarg_0);
            entry.labels.AddRange(patched[broken].labels);
            patched[broken].labels.Clear();
            patched.InsertRange(broken, new[]
            {
                entry,
                new CodeInstruction(OpCodes.Ldfld, upgradeItemField),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, restoreItemMethod),
                new CodeInstruction(OpCodes.Br, completion)
            });
            error = string.Empty;
            return true;
        }

        private static int FindUniqueLog(IList<CodeInstruction> instructions, string marker)
        {
            int found = -1;
            for (int i = 0; i < instructions.Count; i++)
            {
                if (instructions[i].opcode != OpCodes.Ldstr || !(instructions[i].operand is string text)
                    || !text.StartsWith(marker, StringComparison.Ordinal)) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }

        private static bool LoadsField(CodeInstruction instruction, string name) =>
            instruction.opcode == OpCodes.Ldfld && instruction.operand is FieldInfo field && field.Name == name;

        private static bool IsUnconditionalBranch(CodeInstruction instruction) =>
            instruction.opcode == OpCodes.Br || instruction.opcode == OpCodes.Br_S;

        private static bool IsBranch(CodeInstruction instruction, out Label target)
        {
            target = default;
            if (!IsUnconditionalBranch(instruction) || !(instruction.operand is Label label)) return false;
            target = label;
            return true;
        }

        private static int FindUniqueTarget(IList<CodeInstruction> instructions, Label target)
        {
            int found = -1;
            for (int i = 0; i < instructions.Count; i++)
            {
                if (!instructions[i].labels.Contains(target)) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }
    }
}
