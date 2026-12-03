using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace VillageGenerations
{
    internal static class RuntimeEffectRegistry
    {
        private sealed class EffectSpec
        {
            public string Id;
            public float DurationHours;
            public string Type;
            public string[][][] Effects;
            public string DisplayName;
            public string UiGroup;
        }

        private static readonly EffectSpec[] Specs =
        {
            new EffectSpec { Id = "VG_PregnancyCombat", DurationHours = 24f, Type = "AttributeModify", DisplayName = "孕期战斗减益", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "MeleeAttackSpeed" }, new[] { "Multiplier", "1.15" } },
                new[] { new[] { "Attribute", "RangedSpeed" }, new[] { "Multiplier", "1.15" } },
                new[] { new[] { "Attribute", "MeleeChance" }, new[] { "Multiplier", "0.9" } },
                new[] { new[] { "Attribute", "RangedChance" }, new[] { "Multiplier", "0.9" } }
            }},
            new EffectSpec { Id = "VG_MarriageJoy", DurationHours = 24f, Type = "MoodModify", DisplayName = "喜结良缘", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "8" }, new[] { "Description", "喜结良缘" } } } },
            new EffectSpec { Id = "VG_MarriageWarmth", DurationHours = 24f, Type = "MoodModify", DisplayName = "新婚的喜悦", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "4" }, new[] { "Description", "新婚的喜悦" } } } },
            new EffectSpec { Id = "VG_MarriageUnease", DurationHours = 24f, Type = "MoodModify", DisplayName = "不安的婚姻", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "-8" }, new[] { "Description", "不安的婚姻" } } } },
            new EffectSpec { Id = "VG_CoupleSleepJoy", DurationHours = 24f, Type = "MoodModify", DisplayName = "与挚爱共眠", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "6" }, new[] { "Description", "与挚爱共眠" } } } },
            new EffectSpec { Id = "VG_CoupleSleepWarmth", DurationHours = 24f, Type = "MoodModify", DisplayName = "与配偶共眠", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "3" }, new[] { "Description", "与配偶共眠" } } } },
            new EffectSpec { Id = "VG_CoupleSleepUnease", DurationHours = 24f, Type = "MoodModify", DisplayName = "与不合的配偶共眠", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "-4" }, new[] { "Description", "与不合的配偶共眠" } } } },
            new EffectSpec { Id = "VG_PartnerNearbyJoy", DurationHours = 24f, Type = "MoodModify", DisplayName = "配偶在身边", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "3" } } } },
            new EffectSpec { Id = "VG_FamilyNearbyJoy", DurationHours = 24f, Type = "MoodModify", DisplayName = "亲人在身边", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "2" } } } },
            new EffectSpec { Id = "VG_ChildBornJoy", DurationHours = 72f, Type = "MoodModify", DisplayName = "孩子出生的喜悦", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "12" }, new[] { "Description", "孩子出生的喜悦" } } } },
            new EffectSpec { Id = "VG_Nursing", DurationHours = 24f, Type = "AttributeModify", DisplayName = "哺乳期", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "GlobalWorkSpeed" }, new[] { "Multiplier", "0.8" } },
                new[] { new[] { "Attribute", "Hunger" }, new[] { "Multiplier", "1.1" } }
            }},
            new EffectSpec { Id = "VG_InfantNutrition", DurationHours = 24f, Type = "AttributeModify", DisplayName = "幼儿：食量较小", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "Hunger" }, new[] { "Multiplier", "0.5" } }
            }},
            new EffectSpec { Id = "VG_InfantCare", DurationHours = 24f, Type = "AttributeModify", DisplayName = "婴儿期：需要照护", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "GlobalWorkSpeed" }, new[] { "Multiplier", "0" } }
            }},
            new EffectSpec { Id = "VG_ToddlerWork", DurationHours = 24f, Type = "AttributeModify", DisplayName = "幼儿期：工作缓慢", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "GlobalWorkSpeed" }, new[] { "Multiplier", "0.3" } }
            }},
            new EffectSpec { Id = "VG_ChildWork", DurationHours = 24f, Type = "AttributeModify", DisplayName = "年幼：工作缓慢", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "GlobalWorkSpeed" }, new[] { "Multiplier", "0.5" } }
            }},
            new EffectSpec { Id = "VG_Childhood", DurationHours = 24f, Type = "AttributeModify", DisplayName = "年幼", UiGroup = "Stats", Effects = new[] {
                new[] { new[] { "Attribute", "MeleeChance" }, new[] { "Multiplier", "0.75" } },
                new[] { new[] { "Attribute", "RangedChance" }, new[] { "Multiplier", "0.75" } }
            }},
            new EffectSpec { Id = "VG_ChildFamilyComfort", DurationHours = 24f, Type = "MoodModify", DisplayName = "家人在身边", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "4" }, new[] { "Description", "家人在身边" } } } },
            new EffectSpec { Id = "VG_DivorceGrief", DurationHours = 120f, Type = "MoodModify", DisplayName = "离婚的悲伤", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "-20" }, new[] { "Description", "离婚的悲伤" } } } },
            new EffectSpec { Id = "VG_FamilyGrief", DurationHours = 120f, Type = "MoodModify", DisplayName = "失去亲人的悲伤", UiGroup = "Mood", Effects = new[] { new[] { new[] { "BaseValue", "-20" } } } }
        };

        internal static string GetDisplayName(string id)
        {
            foreach (EffectSpec spec in Specs)
                if (spec.Id == id) return spec.DisplayName;
            return null;
        }

        internal static string ResolveMoodId(string key)
        {
            foreach (EffectSpec spec in Specs)
                if (spec.Type == "MoodModify" && key == spec.DisplayName) return spec.Id;
            return key;
        }

        internal static bool EnsureRegistered()
        {
            Type repositoryType = AccessTools.TypeByName("NSMedieval.StatsSystem.EffectorRepository");
            Type effectorType = AccessTools.TypeByName("NSMedieval.StatsSystem.StatEffector");
            Type holderType = AccessTools.TypeByName("NSMedieval.StatsSystem.EffectDetailsHolder");
            Type effectorEnum = AccessTools.TypeByName("NSMedieval.StatsSystem.EffectorType");
            if (repositoryType == null || effectorType == null || holderType == null || effectorEnum == null) return false;
            object repositoryInstance = GetSingleton(repositoryType);
            if (repositoryInstance == null) return false;

            FieldInfo dictionaryField = FindField(repositoryType, "dictionary");
            FieldInfo repositoryListField = FindField(repositoryType, "repository");
            IDictionary dictionary = dictionaryField == null ? null : dictionaryField.GetValue(repositoryInstance) as IDictionary;
            IList repositoryList = repositoryListField == null ? null : repositoryListField.GetValue(repositoryInstance) as IList;
            if (dictionary == null || repositoryList == null) return false;

            foreach (EffectSpec spec in Specs)
            {
                if (dictionary.Contains(spec.Id)) continue;
                object effect = CreateEffect(effectorType, holderType, effectorEnum, spec);
                dictionary.Add(spec.Id, effect);
                repositoryList.Add(effect);
            }
            return true;
        }

        private static object CreateEffect(Type effectorType, Type holderType, Type effectorEnum, EffectSpec spec)
        {
            object effect = Activator.CreateInstance(effectorType, true);
            SetField(effectorType, effect, "id", spec.Id);
            SetField(effectorType, effect, "duration", spec.DurationHours * 60f);
            SetField(effectorType, effect, "category", "village_generations");
            SetField(effectorType, effect, "maxStack", 1);
            SetField(effectorType, effect, "stackMultiplier", 1f);
            SetField(effectorType, effect, "isInstant", false);
            SetField(effectorType, effect, "dontSave", false);
            if (spec.UiGroup != null)
            {
                FieldInfo group = FindField(effectorType, "uiGroup");
                group.SetValue(effect, Enum.Parse(group.FieldType, spec.UiGroup));
                FieldInfo keys = FindField(effectorType, "locKeys");
                Type keyType = keys.FieldType.GetElementType();
                object key = Activator.CreateInstance(keyType, new object[] {
                    String.Empty, spec.DisplayName, spec.DisplayName, spec.DisplayName
                });
                Array names = Array.CreateInstance(keyType, 1);
                names.SetValue(key, 0);
                keys.SetValue(effect, names);
            }

            FieldInfo parametersField = AccessTools.Field(holderType, "parameters");
            Type parameterType = parametersField.FieldType.GetElementType();
            Array effectDetails = Array.CreateInstance(holderType, spec.Effects.Length);
            for (int effectIndex = 0; effectIndex < spec.Effects.Length; effectIndex++)
            {
                object holder = Activator.CreateInstance(holderType, true);
                SetField(holderType, holder, "type", Enum.Parse(effectorEnum, spec.Type));
                string[][] holderParameters = spec.Effects[effectIndex];
                Array parameters = Array.CreateInstance(parameterType, holderParameters.Length);
                for (int i = 0; i < holderParameters.Length; i++)
                {
                    object parameter = Activator.CreateInstance(parameterType, true);
                    SetField(parameterType, parameter, "key", holderParameters[i][0]);
                    SetField(parameterType, parameter, "value",
                        spec.Type == "MoodModify" && holderParameters[i][0] == "Description" ? spec.Id : holderParameters[i][1]);
                    parameters.SetValue(parameter, i);
                }
                parametersField.SetValue(holder, parameters);
                AccessTools.Method(holderType, "GenerateParametersDict")?.Invoke(holder, null);
                effectDetails.SetValue(holder, effectIndex);
            }
            SetField(effectorType, effect, "effects", effectDetails);
            AccessTools.Method(effectorType, "OnAfterDeserialize")?.Invoke(effect, null);
            return effect;
        }

        private static object GetSingleton(Type type)
        {
            PropertyInfo property = AccessTools.Property(type, "Instance");
            MethodInfo getter = property == null ? null : property.GetGetMethod(true);
            if (getter != null && getter.IsStatic && property.GetIndexParameters().Length == 0)
            {
                object instance = property.GetValue(null, null);
                if (instance != null) return instance;
            }
            FieldInfo field = FindField(type, "instance");
            return field == null || !field.IsStatic ? null : field.GetValue(null);
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        private static void SetField(Type type, object target, string name, object value)
        {
            FieldInfo field = FindField(type, name);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            field.SetValue(target, value);
        }
    }
}
