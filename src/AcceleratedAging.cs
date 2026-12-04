using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using NSMedieval;
using NSMedieval.State;
using UnityEngine;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private enum AgingMode { Normal, ChildrenOnly, Everyone }

        private ConfigEntry<AgingMode> agingMode;

        [Serializable]
        private sealed class AgingRecord
        {
            public long LastAnniversary;
            public int EffectiveAge;
        }

        private void DrawAgingMode()
        {
            GUILayout.Label("年龄速度（季节照常轮替）");
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(agingMode.Value == AgingMode.Normal, "正常")) SetAgingMode(AgingMode.Normal);
            if (GUILayout.Toggle(agingMode.Value == AgingMode.ChildrenOnly, "仅未成年 ×4")) SetAgingMode(AgingMode.ChildrenOnly);
            if (GUILayout.Toggle(agingMode.Value == AgingMode.Everyone, "所有人 ×4")) SetAgingMode(AgingMode.Everyone);
            GUILayout.EndHorizontal();
        }

        private void SetAgingMode(AgingMode mode)
        {
            if (agingMode.Value != mode) SetConfigValue(agingMode, mode);
        }

        private void UpdateAcceleratedAging(SaveState state, IList<object> workers)
        {
            var date = WorldDate.Current;
            if (date.DaysInYear <= 0) return;
            foreach (object worker in workers)
            {
                if (!(worker is HumanoidInstance person)) continue;
                string id = GetStableWorkerId(person);
                if (String.IsNullOrEmpty(id)) continue;
                int current = person.GetInfo().Age;
                if (!state.Aging.TryGetValue(id, out AgingRecord record))
                {
                    if (agingMode.Value == AgingMode.Normal ||
                        (agingMode.Value == AgingMode.ChildrenOnly && current >= 18)) continue;
                    FamilyLink birth = state.FamilyLinks.Find(link => link.ChildId == id);
                    long anniversary = date.DaysTotal;
                    if (birth?.BirthDay != null && birth.BirthDay.Value <= date.DaysTotal)
                        anniversary -= (date.DaysTotal - birth.BirthDay.Value) % date.DaysInYear;
                    state.Aging[id] = new AgingRecord { LastAnniversary = anniversary, EffectiveAge = current };
                    continue;
                }

                long elapsedYears = (date.DaysTotal - record.LastAnniversary) / date.DaysInYear;
                for (long year = 0; year < elapsedYears; year++)
                {
                    if (agingMode.Value == AgingMode.Everyone) record.EffectiveAge += 4;
                    else if (agingMode.Value == AgingMode.ChildrenOnly && record.EffectiveAge < 18)
                        record.EffectiveAge = Math.Min(18, record.EffectiveAge + 4);
                    else record.EffectiveAge++;
                }
                if (elapsedYears > 0) record.LastAnniversary += elapsedYears * date.DaysInYear;
                if (record.EffectiveAge > current) SetChildAge(person, record.EffectiveAge);
            }
        }
    }
}
