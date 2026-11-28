using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ForgeOfPotentialRepair
{
    internal static class Refinement
    {
        private const string FailureKey = Plugin.PluginGuid + ".failures";
        private const int FailuresForGuarantee = 2;
        internal static bool BadLuckReady;

        internal static bool TryPatchChance(List<CodeInstruction> instructions, FieldInfo? upgradeItem)
        {
            var method = AccessTools.Method(typeof(Refinement), nameof(SuccessChance));
            var chance = AccessTools.Field(typeof(ItemDrop.ItemData.SharedData), "m_upgradeChance");
            int index = instructions.FindIndex(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, chance));
            if (upgradeItem == null || chance == null || index < 0 || index + 3 >= instructions.Count
                || instructions.Count(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, chance)) != 1
                || instructions[index + 1].opcode.Name?.StartsWith("ldloc", StringComparison.Ordinal) != true
                || (instructions[index + 2].opcode != OpCodes.Blt_Un && instructions[index + 2].opcode != OpCodes.Blt_Un_S)
                || instructions[index + 3].operand is not string marker
                || !marker.StartsWith("Upgrader <color=yellow>succeeded</color>", StringComparison.Ordinal)
                || instructions[index + 1].labels.Count != 0 || instructions[index + 1].blocks.Count != 0)
                return false;

            // Keep the original roll and its seed advancement. Override only the threshold being compared.
            instructions.InsertRange(index + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, upgradeItem),
                new CodeInstruction(OpCodes.Call, method)
            });
            return true;
        }

        internal static float SuccessChance(float baseChance, ItemDrop.ItemData item)
        {
            return BadLuckReady && Plugin.Settings.BadLuckProtection.Value && FailuresAtCurrentQuality(item) >= FailuresForGuarantee
                ? 1f : baseChance;
        }

        internal static void RecordBreak(ItemDrop.ItemData item)
        {
            if (!BadLuckReady || !Plugin.Settings.BadLuckProtection.Value) return;
            int failures = Math.Min(FailuresAtCurrentQuality(item) + 1, FailuresForGuarantee);
            item.m_customData[FailureKey] = item.m_quality.ToString(CultureInfo.InvariantCulture) + ":"
                + failures.ToString(CultureInfo.InvariantCulture);
        }

        private static int FailuresAtCurrentQuality(ItemDrop.ItemData item)
        {
            if (item == null || !item.m_customData.TryGetValue(FailureKey, out var entry)) return 0;
            int split = entry.IndexOf(':');
            return split > 0
                && int.TryParse(entry.Substring(0, split), NumberStyles.None, CultureInfo.InvariantCulture, out int quality)
                && quality == item.m_quality
                && int.TryParse(entry.Substring(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int failures)
                ? Math.Min(failures, FailuresForGuarantee) : 0;
        }

    }

    internal static class ForgeGlow
    {
        internal static void BeforeSetQuality(ref int __0, int ___maxQuality)
        {
            // The scaler drives only the quality effect here. ItemData and other particle systems are untouched.
            if (Plugin.Settings.HideForgeGlow.Value && __0 > ___maxQuality) __0 = ___maxQuality;
        }
    }
}
