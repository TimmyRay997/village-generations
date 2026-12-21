#if VG_WARDROBE
using System;
using System.Collections.Generic;
using System.Globalization;
using NSMedieval;
using NSMedieval.State;

namespace VillageGenerations
{
    // Optional outward-facing interface. All arguments are CLR or native game
    // types. The family mod never loads, references or requires a looks DLL.
    public sealed partial class Plugin
    {
        public static event Action<HumanoidInstance,bool> WardrobeOwnership;
        public static event Action DrawCompanionSettings;
        // Optional hints only. A missing companion keeps the standard pattern.
        public static event Func<int,int> MaternityBuild;

        public static void RefreshAppearance()
        {
            Instance?.RefreshCurrentBodies();
        }

        private int DressSize(int id)
        {
            try
            {
                int hint=MaternityBuild?.Invoke(id) ?? 1;
                return hint>=0 && hint<=2 ? hint:1;
            }
            catch(Exception e)
            {
                if(!outfitWarningLogged)Logger.LogWarning("Standard dress size used. "+e.GetBaseException().Message);
                outfitWarningLogged=true;
                return 1;
            }
        }

        public static int[] AppearanceParents(int id)
        {
            var owner=Instance;
            if(owner==null || !owner.GameplayEnabled || owner.runtimeState==null ||
               !ReferenceEquals(owner.runtimeVillage,GlobalSaveController.CurrentVillageData))return Array.Empty<int>();
            string key=id.ToString(CultureInfo.InvariantCulture);
            var parents=owner.runtimeState.FamilyLinks.Find(x=>x!=null && x.ChildId==key)?.ParentIds;
            if(parents==null || parents.Count==0)return Array.Empty<int>();
            var result=new List<int>(2);
            foreach(string raw in parents)
            {
                if(Int32.TryParse(raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out int parent) &&
                    parent!=id && !result.Contains(parent))result.Add(parent);
                if(result.Count==2)break;
            }
            return result.ToArray();
        }

        public static bool HasFamilyOutfit(int id)
        {
            return Instance!=null && Instance.outfits.ContainsKey(id);
        }

        private void ReportOwnership(HumanoidInstance actor,bool taking)
        {
            var notify=WardrobeOwnership;
            if(notify==null || actor==null)return;
            try { notify(actor,taking); }
            catch(Exception e)
            {
                if(!outfitWarningLogged)Logger.LogWarning("Companion visual notification skipped. "+e.GetBaseException().Message);
                outfitWarningLogged=true;
            }
        }

        private void CompanionSettings()
        {
            try { DrawCompanionSettings?.Invoke(); }
            catch(UnityEngine.ExitGUIException){throw;}
            catch(Exception e)
            {
                if(!outfitWarningLogged)Logger.LogWarning("Companion settings unavailable. "+e.GetBaseException().Message);
                outfitWarningLogged=true;
            }
        }
    }
}
#endif
