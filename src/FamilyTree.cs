using System;
using System.Collections.Generic;
using NSMedieval.State;
using NSMedieval.StatsSystem;
using UnityEngine;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private string familyTreePerson;
        private readonly List<FamilyTreeRow> familyTreeRows = new List<FamilyTreeRow>();

        private sealed class FamilyTreeRow
        {
            public string Id;
            public string Section;
            public GUIContent Content;
        }

        private void RefreshFamilyTree(string person)
        {
            familyTreePerson = person;
            familyTreeRows.Clear();
            if (String.IsNullOrEmpty(person) || !TryLoadState(out SaveState state, out _, out _)) return;
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            if (manager == null) return;
            IList<object> workers = GetFamilyWorkers(manager);
#if TREE_PREVIEW
            BuildPedigreeView(state, person, workers);
            return;
#else
            AddTreeRow("本人", person, workers);
            FamilyLink origin = state.FamilyLinks.Find(link => link.ChildId == person);
            if (origin != null)
                foreach (string parent in origin.ParentIds)
                    AddTreeRow("父母", parent, workers);
            AddTreeRow("配偶", GetActiveSpouseId(state, person), workers);
            foreach (FamilyLink child in state.FamilyLinks)
            {
                if (!child.ParentIds.Contains(person)) continue;
                AddTreeRow("子女", child.ChildId, workers);
                AddTreeRow("    子女的配偶", GetActiveSpouseId(state, child.ChildId), workers);
                foreach (FamilyLink grandchild in state.FamilyLinks)
                    if (grandchild.ParentIds.Contains(child.ChildId))
                        AddTreeRow("    孙辈", grandchild.ChildId, workers);
            }
#endif
        }

        private void AddTreeRow(string section, string id, IList<object> workers)
        {
            if (String.IsNullOrEmpty(id)) return;
            var worker = FindWorkerById(workers, id) as HumanoidInstance;
            string display = GetFamilyDisplayName(worker, "#" + id);
            if (worker != null) display += " (" + worker.GetInfo().Age + ")";
            familyTreeRows.Add(new FamilyTreeRow
            {
                Id = id,
                Section = section,
                Content = new GUIContent(display, worker == null ? "未在当前聚落找到角色资料" : GetTreeOccupation(worker))
            });
        }

        private static string GetTreeOccupation(HumanoidInstance worker)
        {
            string bestName = null;
            int bestLevel = -1;
            string favoriteName = null;
            int favoritePreference = 0;
            foreach (SkillType skillType in Enum.GetValues(typeof(SkillType)))
            {
                if (skillType == SkillType.None) continue;
                var skill = worker.Skills?.GetSkill(skillType);
                if (skill == null) continue;
                int level = skill.Level;
                if (level > bestLevel)
                {
                    bestLevel = level;
                    bestName = skillType.ToString();
                }
                int preference = skill.GetGoalPreferenceLevel();
                if (preference > favoritePreference)
                {
                    favoritePreference = preference;
                    favoriteName = skillType.ToString();
                }
            }
            if (bestName == null) return "暂无职业资料";
            string rank = bestLevel >= 40 ? "宗师级" : bestLevel >= 25 ? "熟练的" : bestLevel >= 10 ? "当学徒的" : "蹩脚的";
            string occupation = rank + " " + bestName + " (" + bestLevel + ")";
            if (favoriteName != null && favoriteName != bestName)
                occupation = "想当 " + favoriteName + " 的 " + occupation;
            return occupation;
        }

        private void DrawFamilyTree()
        {
            if (GUILayout.Button("返回家庭名单")) familyTreePerson = null;
            string nextPerson = null;
            foreach (FamilyTreeRow row in familyTreeRows)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(row.Section, GUILayout.Width(110));
                if (GUILayout.Button(row.Content)) nextPerson = row.Id;
                GUILayout.EndHorizontal();
            }
            GUILayout.Label(GUI.tooltip);
            if (nextPerson != null) RefreshFamilyTree(nextPerson);
        }
    }
}
