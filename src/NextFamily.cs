#if VG_NEXT
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using NSMedieval.State;
using NSMedieval.StatsSystem;
using UnityEngine;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private ConfigEntry<bool> inheritReligion;
#if VG_WARDROBE
        private ConfigEntry<bool> childOutfits, maternityOutfits, maternityOverArmor, maternityPose;
#else
        private ConfigEntry<bool> summerBump;
#endif
        private bool applyingDefaults;

        private static bool RecoverFirstYear(FamilyLink link,int age,long spawn,long now,int minutes,int year,int season)
        {
            if(link==null || link.BirthDay.HasValue || link.InfantCareUntilDay!=0 ||
                age!=1 || minutes<=0 || season<=0 || year<=0 || spawn<=0 || spawn>=now) return false;
            long born=spawn/minutes;
            long today=now/minutes;
            // A missing native timestamp can be set when a creature first loads.
            // Do not turn that into a new birth or change any older recorded date.
            if(born>=today || today-born>=year) return false;
            link.BirthDay=born;
            link.InfantCareUntilDay=born+InfantCareDays;
            return true;
        }

        private void RecoverLegacyCare(SaveState state,IList<object> workers)
        {
            var date=NSMedieval.WorldDate.Current;
            foreach(var link in state.FamilyLinks)
            {
                if(link==null || link.BirthDay.HasValue || link.InfantCareUntilDay!=0 ||
                    link.ParentIds==null || link.ParentIds.Count==0 || state.HandledLosses.Contains(link.ChildId)) continue;
                var child=FindWorkerById(workers,link.ChildId) as HumanoidInstance;
                if(child==null || !child.IsWorker()) continue;
                if(RecoverFirstYear(link,child.GetInfo().Age,child.SpawnTime,date.MinutesTotal,date.MinutesInDay,date.DaysInYear,date.DaysInSeason))
                    Logger.LogInfo("Recovered an infant care interval from native spawn time for "+link.ChildId+
                        " birth="+link.BirthDay+" until="+link.InfantCareUntilDay+".");
            }
        }

        private void RestoreInOneWrite(Action apply)
        {
            bool autosave=Config.SaveOnConfigSet;
            applyingDefaults=true;
            Config.SaveOnConfigSet=false;
            try { apply(); }
            finally
            {
                Config.SaveOnConfigSet=autosave;
                applyingDefaults=false;
            }
            Config.Save();
        }

        private void DrawNextOptions()
        {
            bool religion=GUILayout.Toggle(inheritReligion.Value,"新生儿随父母一方的宗教");
            if(religion!=inheritReligion.Value) SetConfigValue(inheritReligion,religion);
#if VG_WARDROBE
            bool kids=GUILayout.Toggle(childOutfits.Value,"儿童体型和童装（实验）");
            bool maternity=GUILayout.Toggle(maternityOutfits.Value,"孕装与显怀（实验）");
            bool over=maternityOverArmor.Value;
            bool pose=maternityPose.Value;
            if(maternity)
            {
                over=GUILayout.Toggle(over,"  全孕期显示孕装（盖住身甲，防护不变）");
                pose=GUILayout.Toggle(pose,"  孕中晚期空手托腹（实验）");
            }
            CompanionSettings();
            if(kids==childOutfits.Value && maternity==maternityOutfits.Value &&
                over==maternityOverArmor.Value && pose==maternityPose.Value) return;
            if(kids!=childOutfits.Value)SetConfigValue(childOutfits,kids);
            if(maternity!=maternityOutfits.Value)SetConfigValue(maternityOutfits,maternity);
            if(over!=maternityOverArmor.Value)SetConfigValue(maternityOverArmor,over);
            if(pose!=maternityPose.Value)SetConfigValue(maternityPose,pose);
#else
            bool bump=GUILayout.Toggle(summerBump.Value,"孕中后期显怀（无甲夏装，实验）");
            if(bump==summerBump.Value) return;
            SetConfigValue(summerBump,bump);
#endif
            RefreshCurrentBodies();
        }

        private void RefreshCurrentBodies()
        {
            if(!GameplayEnabled || runtimeState==null || !settlementLoaded) return;
            var manager=NSMedieval.Manager.WorkerManager.Instance;
            if(manager!=null) UpdateFamilyVisuals(runtimeState,GetWorkers(manager));
        }

        private static bool ValidReligion(float? value) => value.HasValue && value>=0f && value<=100f;

        private static float? ParentReligion(IList<object> workers,string id)
        {
            try
            {
                if(String.IsNullOrEmpty(id)) return null;
                var person=FindWorkerById(workers,id) as HumanoidInstance;
                var value=person?.Stats?.GetStat(StatType.ReligiousAlignment)?.Current;
                return ValidReligion(value) ? value : null;
            }
            catch(Exception) { return null; }
        }

        private float? PickReligion(IList<object> workers,Pregnancy pregnancy)
        {
            var a=ParentReligion(workers,pregnancy.MotherId);
            var b=ParentReligion(workers,pregnancy.FatherId);
            if(!a.HasValue) return b;
            if(!b.HasValue) return a;
            return Random.Next(2)==0?a:b;
        }

        private void ApplyNewbornReligion(HumanoidInstance child,Pregnancy pregnancy,IList<object> workers)
        {
            if(!inheritReligion.Value || child==null) return;
            try
            {
                // Older pregnancies may have no selection yet. Never resample a stored
                // alignment or reapply it to an existing child when loading a save.
                if(!ValidReligion(pregnancy.InheritedReligion))
                    pregnancy.InheritedReligion=PickReligion(workers,pregnancy);
                if(ValidReligion(pregnancy.InheritedReligion))
                    child.SetReligiousAlignment(pregnancy.InheritedReligion.Value);
            }
            catch(Exception e)
            {
                Logger.LogWarning("A newborn kept its generated religion. "+e.GetBaseException().Message);
            }
        }
    }
}
#endif
