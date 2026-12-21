#if TREE_PREVIEW
using System;
using System.Collections.Generic;
using NSMedieval.State;
using NSMedieval.StatsSystem;
using NSMedieval.State.WorkerJobs;
using NSMedieval.Repository;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private sealed class FamilyProfile
        {
            public string Name;
            public int Age;
            public string Occupation;
            public string Departure;
        }

        private static string Rank(int level) => level >= 50 ? "传奇的" : level >= 40 ? "宗师级的" :
            level >= 30 ? "大师级的" : level >= 20 ? "老练的" : level >= 10 ? "熟练的" :
            level >= 5 ? "学徒级的" : "蹩脚的";

        private static string Trade(SkillType skill)
        {
            switch (skill)
            {
                case SkillType.AnimalHandling: return "驯兽师";
                case SkillType.Botanical: return "园丁";
                case SkillType.Carpentry: return "木匠";
                case SkillType.Construction: return "建筑师";
                case SkillType.Culinary: return "厨师";
                case SkillType.Intelectual: return "学者";
                case SkillType.Marksman: return "射手";
                case SkillType.Medicine: return "医师";
                case SkillType.Melee: return "剑士";
                case SkillType.Smithing: return "铁匠";
                case SkillType.Speechcraft: return "演说家";
                case SkillType.Tailoring: return "裁缝";
                case SkillType.Mining: return "矿工";
                case SkillType.Art: return "艺术家";
                default: return skill.ToString();
            }
        }

        private static string HelpAt(JobType job)
        {
            switch (job)
            {
                case JobType.Hauling: return "搬运";
                case JobType.Mining: return "采矿";
                case JobType.Construction: return "建造";
                case JobType.Crafting: return "制作";
                case JobType.Harvesting: return "收割";
                case JobType.Hunting: return "狩猎";
                case JobType.PlantCropfields: return "播种";
                case JobType.PlantCutting: return "伐木";
                case JobType.Smithing: return "锻造";
                case JobType.Carpentry: return "木工";
                case JobType.Cooking: return "烹饪";
                case JobType.Tailoring: return "缝纫";
                case JobType.Research: return "研究";
                case JobType.TendWounds: return "医疗";
                case JobType.Animal: return "驯养";
                case JobType.Art: return "艺术创作";
                case JobType.Fishing: return "捕鱼";
                case JobType.Alchemy: return "炼金";
                default: return null;
            }
        }

        private sealed class Career
        {
            private SkillType best, ambition, assigned;
            private JobType assignment;
            private int level = -1, interest = 3, interestLevel = -1, priority = Int32.MaxValue;
            private bool tied;

            public void Skill(SkillType type,int value,int preference)
            {
                if (type == SkillType.None || preference == (int)GoalPreferenceLevel.Incapable) return;
                if (value > level) { level=value; best=type; }
                if (preference >= (int)GoalPreferenceLevel.Eager &&
                    (preference > interest || (preference == interest && value > interestLevel)))
                {
                    interest=preference; interestLevel=value; ambition=type;
                }
            }

            public void Job(JobType job, SkillType related, int order)
            {
                if (order <= 0 || order > priority || HelpAt(job) == null) return;
                if (priority == order) { if (assignment!=job) tied=true; return; }
                priority=order; assignment=job; assigned=related; tied=false;
            }

            public string Title()
            {
                if (level < 0) return null;
                string result = Rank(level)+Trade(best)+"（"+level+"）";
                if (ambition != SkillType.None && ambition != best)
                    result += " · 想当"+Trade(ambition);
                if (!tied && assignment != JobType.None && assigned != best &&
                    (ambition == SkillType.None || assigned != ambition))
                    result += " · 正在帮忙"+HelpAt(assignment);
                return result;
            }
        }

        private static readonly SkillType[] TreeSkills=(SkillType[])Enum.GetValues(typeof(SkillType));
        private bool jobReadWarning;
        private void CaptureProfile(SaveState state,object raw,string departure=null)
        {
            if (!(raw is HumanoidInstance person)) return;
            try
            {
                string id=GetStableWorkerId(raw);
                if (String.IsNullOrEmpty(id)) return;
                if (state.Profiles==null) state.Profiles=new Dictionary<string,FamilyProfile>();
                if (!state.Profiles.TryGetValue(id,out var profile) || profile==null)
                    state.Profiles[id]=profile=new FamilyProfile();
                if (profile.Departure=="death") return;
                if (departure!=null) profile.Departure=departure;
                if (departure==null && profile.Departure!=null) return;
                profile.Name=GetFamilyDisplayName(raw,profile.Name??"#"+id);
                profile.Age=person.GetInfo().Age;
                if (profile.Age < 2)
                {
                    // The native generator assigns adult skills even to newborns.
                    var birth=state.FamilyLinks.Find(link=>link.ChildId==id);
                    profile.Occupation=ChildWorkEffect(birth,profile.Age,NSMedieval.WorldDate.Current.DaysTotal)=="VG_InfantCare"
                        ? "幼儿 · 尚在照护期" : "幼儿";
                    return;
                }
                var career=new Career();
                foreach(var type in TreeSkills)
                {
                    if(type==SkillType.None) continue;
                    var skill=person.Skills?.GetSkill(type);
                    if(skill!=null) career.Skill(type,skill.Level,skill.GetGoalPreferenceLevel());
                }
                try
                {
                    var jobs=person.IJobBehaviour;
                    if(profile.Age>=16 && jobs?.Jobs!=null && JobRepository.Instance!=null)
                        foreach(var job in JobRepository.Instance.GetWorkerJobs())
                        {
                            if(job==null || !jobs.Jobs.IsJobActive(job.JobType) || HelpAt(job.JobType)==null) continue;
                            int order=NSMedieval.UI.Utils.JobUtils.GetJobPriorityDisplay(jobs.GetJobPriorityTruncated(job.JobType),true);
                            career.Job(job.JobType,job.RelatedSkill,order);
                        }
                }
                catch(Exception e)
                {
                    if(!jobReadWarning) Logger.LogWarning("Job priorities unavailable: "+e.Message);
                    jobReadWarning=true;
                }
                profile.Occupation=profile.Age<16 ? "学习中 · "+(career.Title()??"暂无技能资料") : career.Title()??"暂无职业资料";
            }
            catch(Exception e)
            {
                if(!jobReadWarning) Logger.LogWarning("Partial tree profile: "+e.Message);
                jobReadWarning=true;
            }
        }

        private void CaptureProfiles(SaveState state,IList<object> workers)
        {
            foreach(var worker in workers) CaptureProfile(state,worker);
        }

        private static string DepartureLabel(FamilyProfile profile) =>
            profile?.Departure=="death"?"已故":profile?.Departure=="banished"?"已驱逐":null;

        private static string ProfileName(SaveState state, string id)
        {
            if(state?.Profiles!=null && state.Profiles.TryGetValue(id,out var profile) &&
                !String.IsNullOrWhiteSpace(profile?.Name)) return profile.Name;
            return "#"+id;
        }

        private void AppendHistoricalRows(SaveState state)
        {
            if(state?.Profiles==null) return;
            var shown=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in familyMenuRows) shown.Add(row.Id);
            foreach(var item in state.Profiles)
            {
                if(item.Value==null || shown.Contains(item.Key)) continue;
                string status=DepartureLabel(item.Value);
                if(status==null && !familyRosterReadOnly) continue;
                string label=ProfileName(state,item.Key);
                if(status==null)
                {
                    if(item.Value.Age>0) label+=" ("+item.Value.Age+")";
                    string spouseId=GetActiveSpouseId(state,item.Key);
                    if(!String.IsNullOrEmpty(spouseId)) label+="  ·  配偶："+ProfileName(state,spouseId);
                    status="未在本图";
                }
                familyMenuRows.Add(new FamilyMenuRow{Id=item.Key,TreeOnly=true,Label=label+"  ·  "+status});
            }
        }
    }
}
#endif
