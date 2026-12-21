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

        private static int NextAge(int age, AgingMode mode)
        {
            if (mode == AgingMode.Everyone) return age + 4;
            if (mode == AgingMode.ChildrenOnly && age < 18) return Math.Min(18, age + 4);
            return age + 1;
        }

        // The native birthday can run on either side of our once-per-day update.
        // Project the age without advancing the marker. Only the daily update
        // advances LastAnniversary, including when a save is loaded on that day.
        private static int ProjectChildAge(AgingRecord record, long today, int yearLength, AgingMode mode)
        {
            if (record == null || yearLength <= 0 || record.LastAnniversary < 0 ||
                record.LastAnniversary > today || record.EffectiveAge < 1 || record.EffectiveAge >= 22) return 0;
            long years = (today - record.LastAnniversary) / yearLength;
            int age = record.EffectiveAge;
            while (years-- > 0 && age < 22) age = NextAge(age, mode);
            return age < 22 ? age : 0;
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
                        (agingMode.Value == AgingMode.ChildrenOnly && current >= 18 && current != 22)) continue;
                    FamilyLink birth = state.FamilyLinks.Find(link => link.ChildId == id);
                    // A legacy or freshly loaded save may already contain the
                    // native minimum age. Correct it before recording a new baseline.
                    if (birth != null && current == 22)
                        current = RestoreRecordedChildAge(person, birth, current);
                    if (agingMode.Value == AgingMode.ChildrenOnly && current >= 18) continue;
                    long anniversary = date.DaysTotal;
                    if (birth?.BirthDay != null && birth.BirthDay.Value <= date.DaysTotal)
                        anniversary -= (date.DaysTotal - birth.BirthDay.Value) % date.DaysInYear;
                    state.Aging[id] = new AgingRecord { LastAnniversary = anniversary, EffectiveAge = current };
                    continue;
                }

                long elapsedYears = (date.DaysTotal - record.LastAnniversary) / date.DaysInYear;
                for (long year = 0; year < elapsedYears; year++)
                {
                    record.EffectiveAge = NextAge(record.EffectiveAge, agingMode.Value);
                }
                if (elapsedYears > 0) record.LastAnniversary += elapsedYears * date.DaysInYear;
                if (record.EffectiveAge > current) SetChildAge(person, record.EffectiveAge);
            }
        }
    }
}
