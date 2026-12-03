using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NSMedieval;
using NSMedieval.StatsSystem;
using NSMedieval.UI;
using NSMedieval.UI.Utils;

namespace VillageGenerations
{
    [HarmonyPatch]
    internal static class MissingMoodEffectNamePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(EffectorLayoutItemView), "SetStatData",
                new[] { typeof(EffectorViewData), typeof(int), typeof(BodyType) });
            yield return AccessTools.Method(typeof(MoodEffectorTooltipView), "GetLinesToShow");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var originalName = AccessTools.Method(typeof(UiUtils), "GetEffectorName", new[] { typeof(StatEffector), typeof(BodyType) });
            var safeName = AccessTools.Method(typeof(MissingMoodEffectNamePatch), nameof(GetSafeName));
            var safeLookup = AccessTools.Method(typeof(MissingMoodEffectNamePatch), nameof(FindEffect));
            foreach (CodeInstruction instruction in instructions.MethodReplacer(originalName, safeName))
            {
                if (instruction.operand is MethodInfo method && method.Name == "GetByID" &&
                    method.ReturnType == typeof(StatEffector))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = safeLookup;
                }
                yield return instruction;
            }
        }

        private static StatEffector FindEffect(EffectorRepository repository, string key) =>
            string.IsNullOrEmpty(key) ? null : repository?.GetByID(RuntimeEffectRegistry.ResolveMoodId(key));

        private static string GetSafeName(StatEffector effect, BodyType bodyType)
        {
            if (effect == null) return "未知心情效果";
            string displayName = RuntimeEffectRegistry.GetDisplayName(effect.GetID());
            if (displayName != null) return displayName;
            if (effect.LocKeys == null || effect.LocKeys.Length == 0) return effect.GetID();
            return UiUtils.GetEffectorName(effect, bodyType);
        }
    }

    [HarmonyPatch(typeof(MoodEffectorTooltipView), "GetLinesToShow")]
    internal static class MissingMoodTooltipPatch
    {
        private static bool Prefix(MoodEffectorTooltipView __instance, ref List<string> __result)
        {
            string key = AccessTools.Property(typeof(CreatureBaseTooltipView), "KeyId")?.GetValue(__instance) as string;
            if (!string.IsNullOrEmpty(key) && EffectorRepository.Instance?.GetByID(RuntimeEffectRegistry.ResolveMoodId(key)) != null)
                return true;
            __result = new List<string> { "未知心情效果" };
            return false;
        }
    }
}
