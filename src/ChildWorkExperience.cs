using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NSMedieval.Goap;
using NSMedieval.State;
using NSMedieval.StatsSystem;
using Preference = NSMedieval.State.WorkerJobs.GoalPreferenceLevel;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        internal float RewardChildWork(object agent, SkillType skill, float amount, bool timeBased = false)
        {
            if (!GameplayEnabled || amount <= 0f || !(agent is HumanoidInstance child) ||
                !childApprentices.TryGetValue(child, out FamilyLink link)) return amount;

            bool halfSpeedAge = child.GetInfo().Age < 10;
            float work = timeBased && halfSpeedAge ? amount * 0.5f : amount;
            var workerSkill = child.Skills?.GetSkill(skill);
            if (workerSkill != null && workerSkill.GetGoalPreferenceLevel() < (int)Preference.Eager)
            {
                if (link.SkillPractice == null) link.SkillPractice = new Dictionary<SkillType, float>();
                link.SkillPractice.TryGetValue(skill, out float previous);
                float total = previous + work;
                link.SkillPractice[skill] = total;

                // First roll at 400 native work XP, then one roll per additional 100.
                int rolls = Math.Max(0, (int)(total / 100f) - 3) - Math.Max(0, (int)(previous / 100f) - 3);
                if (rolls > 0 && UnityEngine.Random.value < 1d - Math.Pow(0.9d, rolls))
                    workerSkill.SetGoalPreferenceLevel((int)Preference.Eager);
            }

            return work * (halfSpeedAge ? 8f : 4f);
        }
    }

    [HarmonyPatch]
    internal static class ChildWorkExperiencePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // Patch XP at confirmed work sources so conversations, combat and debug XP retain native behavior.
            string[] sources =
            {
                "NSMedieval.State.ProductionStepWorker",
                "NSMedieval.Goap.Actions.MapResourceActions",
                "NSMedieval.Goap.Goals.ConstructBuildingGoal",
                "NSMedieval.Goap.Goals.FishingGoal",
                "NSMedieval.Goap.Goals.PlantCropsGoal",
                "NSMedieval.Goap.Goals.HarvestAnimalGoal",
                "NSMedieval.Goap.Goals.SlaughterAnimalGoal",
                "NSMedieval.Goap.Goals.TameAnimalGoal",
                "NSMedieval.Goap.Goals.TrainAnimalGoal",
                "NSMedieval.Goap.Goals.TendWoundsGoal",
                "NSMedieval.Goap.Goals.RecruitPrisonerGoal"
            };
            foreach (string source in sources)
            {
                Type type = typeof(HumanoidInstance).Assembly.GetType(source);
                if (type == null) continue;
                foreach (MethodInfo method in RewardMethods(type)) yield return method;
                foreach (Type nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    foreach (MethodInfo method in RewardMethods(nested)) yield return method;
            }
        }

        private static IEnumerable<MethodInfo> RewardMethods(Type type)
        {
            MethodInfo readInstructions = AccessTools.GetDeclaredMethods(typeof(PatchProcessor)).Find(method =>
                method.Name == "GetOriginalInstructions" && !method.GetParameters()[1].ParameterType.IsByRef);
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
            {
                if (method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                var instructions = (List<CodeInstruction>)readInstructions.Invoke(null, new object[] { method, null });
                if (instructions.Exists(IsXpCall)) yield return method;
            }
        }

        private static bool IsXpCall(CodeInstruction instruction)
        {
            if ((instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt) ||
                !(instruction.operand is MethodInfo method) || method.Name != "AddExperience" ||
                method.ReturnType != typeof(void) || method.IsStatic) return false;
            var parameters = method.GetParameters();
            return parameters.Length == 3 && parameters[0].ParameterType == typeof(SkillType) &&
                parameters[1].ParameterType == typeof(float) && parameters[2].ParameterType == typeof(bool);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (IsXpCall(instruction))
                {
                    var reward = (MethodInfo)instruction.operand;
                    string wrapper = original.DeclaringType.FullName == "NSMedieval.Goap.Goals.ConstructBuildingGoal"
                        ? nameof(RewardConstruction) : nameof(RewardWork);
                    instruction.operand = AccessTools.Method(typeof(ChildWorkExperiencePatch), wrapper,
                        new[] { reward.DeclaringType, typeof(SkillType), typeof(float), typeof(bool) });
                    instruction.opcode = OpCodes.Call;
                }
                yield return instruction;
            }
        }

        private static void RewardConstruction(HumanoidInstance agent, SkillType skill, float amount, bool popup) =>
            agent.AddExperience(skill, Plugin.Instance?.RewardChildWork(agent, skill, amount, true) ?? amount, popup);

        private static void RewardWork(HumanoidInstance agent, SkillType skill, float amount, bool popup) =>
            agent.AddExperience(skill, AdjustWorkExperience(agent, skill, amount), popup);

        private static void RewardWork(IHarvestAgent agent, SkillType skill, float amount, bool popup) =>
            agent.AddExperience(skill, AdjustWorkExperience(agent, skill, amount), popup);

        private static void RewardWork(IToolAgent agent, SkillType skill, float amount, bool popup) =>
            agent.AddExperience(skill, AdjustWorkExperience(agent, skill, amount), popup);

        private static void RewardWork(IProductionAgent agent, SkillType skill, float amount, bool popup) =>
            agent.AddExperience(skill, AdjustWorkExperience(agent, skill, amount), popup);

        private static float AdjustWorkExperience(object agent, SkillType skill, float amount) =>
            Plugin.Instance?.RewardChildWork(agent, skill, amount) ?? amount;
    }
}
