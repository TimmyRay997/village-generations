using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NSMedieval;
using NSMedieval.Manager;
using NSMedieval.Model;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.View;
using UnityEngine;
using U=UnityEngine.Object;

namespace VillageLooks
{
    [BepInPlugin(Guid,"Village Looks","0.1.0")]
    [BepInDependency("local.villagegenerations.goingmedieval",BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid="local.villagelooks.goingmedieval";
        internal static Plugin Instance;
        private Harmony harmony;
        private LookRunner host;
        private ConfigEntry<bool> faces,bodies,inherit,hair,painted;
        private EventInfo ownerEvent,settingsEvent,sizeEvent;
        private Action refreshFamily;
        private Func<int,int[]> parentLookup;
        private Func<int,bool> familyBody;
        private readonly Dictionary<int,Look> people=new Dictionary<int,Look>();
        private readonly Dictionary<int,HumanoidInstance> pending=new Dictionary<int,HumanoidInstance>();
        private readonly Dictionary<CreatureInfoBase,HumanoidInstance> infos=new Dictionary<CreatureInfoBase,HumanoidInstance>();
        private Lineage lineage;
        private object village;
        private bool scheduled,reported;
        private int generation;

        private void Awake()
        {
            Instance=this;
            faces=Config.Bind("Appearance","Faces",true,"Use sculpted head silhouettes on settlers without headgear. Unpainted in the original game style by default.");
            painted=Config.Bind("Appearance","PaintedFaces",false,"Optional stylised eyes, brows and lips. Off by default. Does not change the inherited proportions.");
            hair=Config.Bind("Appearance","Hairstyles",true,"Fit compatible hairstyles to the new faces. Uses the settler's own hair colour. Unknown styles remain native.");
            bodies=Config.Bind("Appearance","AdultBodies",true,"Show an apprentice tunic at 16-17 and varied builds at 18+ in supported summer or winter clothing. Armour retains priority.");
            inherit=Config.Bind("Appearance","FamilyResemblance",true,"Read parent links if Village Generations 0.5.3 or later is active. Does not write game or family saves.");
            var go=new GameObject("Village Looks outfit queue");
            U.DontDestroyOnLoad(go);
            host=go.AddComponent<LookRunner>();
            Connect();
            harmony=new Harmony(Guid);
            Hook(typeof(WorkerManager),"OnLoadingComplete",nameof(Loaded));
            Hook(typeof(WorkerManager),"InstantiateWorker",nameof(Arrival));
            Hook(typeof(WorkerManager),"RemoveWorker",nameof(Left));
            Hook(typeof(HumanoidBodyPreview),"EquipItem",nameof(Worn));
            Hook(typeof(HumanoidBodyPreview),"DropItem",nameof(Worn));
            Hook(typeof(CreatureInfoBase),"SetAge",nameof(AgeChanged));
            var loader=typeof(NSMedieval.Controllers.AddressableSceneLoadingManager);
            Hook(loader,"ReloadMainScene",nameof(Leaving),true);
            Hook(loader,"LoadHomeScene",nameof(Leaving),true);
            Logger.LogInfo("Village Looks ready. Optional family link="+(parentLookup!=null));
        }

        private void Connect()
        {
            try
            {
                var family=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="VillageGenerations")
                    ?.GetType("VillageGenerations.Plugin",false);
                var parents=family?.GetMethod("AppearanceParents",BindingFlags.Static|BindingFlags.Public);
                var claimed=family?.GetMethod("HasFamilyOutfit",BindingFlags.Static|BindingFlags.Public);
                if(parents==null || claimed==null)return;
                parentLookup=(Func<int,int[]>)Delegate.CreateDelegate(typeof(Func<int,int[]>),parents);
                familyBody=(Func<int,bool>)Delegate.CreateDelegate(typeof(Func<int,bool>),claimed);
                ownerEvent=family.GetEvent("WardrobeOwnership");
                settingsEvent=family.GetEvent("DrawCompanionSettings");
                sizeEvent=family.GetEvent("MaternityBuild");
                ownerEvent?.AddEventHandler(null,new Action<HumanoidInstance,bool>(Ownership));
                settingsEvent?.AddEventHandler(null,new Action(Settings));
                sizeEvent?.AddEventHandler(null,new Func<int,int>(SizeForDress));
                var refit=family.GetMethod("RefreshAppearance",BindingFlags.Static|BindingFlags.Public);
                if(refit!=null)refreshFamily=(Action)Delegate.CreateDelegate(typeof(Action),refit);
            }
            catch(Exception e){Warn(e);}
        }

        private int SizeForDress(int id)
        {
            if(!bodies.Value)return 1;
            var active=GlobalSaveController.CurrentVillageData;
            if(active==null)return 1;
            if(lineage!=null && ReferenceEquals(active,village))return lineage.For(id).Build;
            // The family loader can request a pattern before our load callback.
            return new Lineage(active.MapSeed,inherit.Value?parentLookup:null).For(id).Build;
        }
        private void Settings()
        {
            GUILayout.Space(5);
            GUILayout.Label("Village Looks · 人物外观");
            bool face=GUILayout.Toggle(faces.Value,"人物头型与脸部轮廓");
            bool coiffure=face?GUILayout.Toggle(hair.Value,"  贴合新脸型的发型"):hair.Value;
            bool detail=face?GUILayout.Toggle(painted.Value,"  彩绘五官（含眼睛，默认关闭）"):painted.Value;
            bool body=GUILayout.Toggle(bodies.Value,"成年体型、便服和学徒装");
            bool family=GUILayout.Toggle(inherit.Value,"从双亲继承外貌特征");
            if(face==faces.Value && body==bodies.Value && family==inherit.Value && coiffure==hair.Value && detail==painted.Value)return;
            faces.Value=face;bodies.Value=body;inherit.Value=family;hair.Value=coiffure;painted.Value=detail;
            Refresh();
            refreshFamily?.Invoke();
        }

        private void OnDestroy()
        {
            if(Instance!=this)return;
            ownerEvent?.RemoveEventHandler(null,new Action<HumanoidInstance,bool>(Ownership));
            settingsEvent?.RemoveEventHandler(null,new Action(Settings));
            sizeEvent?.RemoveEventHandler(null,new Func<int,int>(SizeForDress));
            Instance=null;
            Clear();
            if(host!=null)U.Destroy(host.gameObject);
            harmony?.UnpatchSelf();
        }
        private void Hook(Type type,string method,string handler,bool prefix=false)
        {
            try
            {
                var target=AccessTools.Method(type,method,prefix?Type.EmptyTypes:null);
                if(target==null)throw new MissingMethodException(type.Name,method);
                var patch=new HarmonyMethod(typeof(Plugin),handler);
                harmony.Patch(target,prefix?patch:null,prefix?null:patch);
            }
            catch(Exception e){Logger.LogWarning("Village Looks skipped "+method+". "+e.GetBaseException().Message);}
        }
        private void Warn(Exception e)
        {
            if(!reported)Logger.LogWarning("Appearance skipped. "+e.GetBaseException().Message);
            reported=true;
        }
        private static void Loaded()
        {
            try{Instance?.Refresh();}catch(Exception e){Instance?.Warn(e);}
        }
        private static void Left(HumanoidInstance __0)
        {
            try{if(__0!=null)Instance?.Forget(__0);}catch(Exception e){Instance?.Warn(e);}
        }
        private static void Arrival(HumanoidInstance __0)
        {
            try{Instance?.Queue(__0,true);}catch(Exception e){Instance?.Warn(e);}
        }
        private static void AgeChanged(CreatureInfoBase __instance)
        {
            try
            {
                var mod=Instance;
                if(mod!=null && mod.infos.TryGetValue(__instance,out var worker))mod.Queue(worker,false);
            }
            catch(Exception e){Instance?.Warn(e);}
        }
        private static void Worn(HumanoidBodyPreview __instance,Equipment __0)
        {
            try
            {
                if(Instance==null || __instance==null || __0==null ||
                    (__0.EquipmentSlots & (EquipmentSlotType.Body|EquipmentSlotType.Head|EquipmentSlotType.BodyArmor))==0)return;
                var h=__instance.HumanoidInstance;
                if(h==null || h.HasDisposed || !h.IsWorker())return;
                var view=h.GetAgentView<HumanoidView>();
                if(view==null || !ReferenceEquals(view.BodyPreview,__instance))return;
                Instance.Discard(h.UniqueId);
                Instance.Queue(h,false);
            }
            catch(Exception e){Instance?.Warn(e);}
        }
        private static void Leaving()
        {
            try{Instance?.Clear();}catch(Exception e){Instance?.Warn(e);}
        }

        private void Ownership(HumanoidInstance h,bool taking)
        {
            if(h==null || h.HasDisposed)return;
            if(taking)
            {
                if(people.TryGetValue(h.UniqueId,out var old))old.DropBody();
            }
            else Queue(h,false);
        }

        private void Discard(int id)
        {
            if(!people.TryGetValue(id,out var old))return;
            people.Remove(id);
            old.Clear();
        }
        private void Forget(HumanoidInstance h)
        {
            pending.Remove(h.UniqueId);
            Discard(h.UniqueId);
            if(h.GetInfo()!=null)infos.Remove(h.GetInfo());
        }

        private void Clear()
        {
            ++generation;
            scheduled=false;pending.Clear();infos.Clear();lineage=null;village=null;
            foreach(var item in people.Values)item.Clear();
            people.Clear();
        }

        private void Refresh()
        {
            Clear();
            var active=GlobalSaveController.CurrentVillageData;
            if(active==null || active.IsSecondMap || host==null)return;
            village=active;
            host.StartCoroutine(Load(generation));
        }

        private IEnumerator Load(int version)
        {
            yield return null;
            yield return null;
            yield return null;
            if(!Valid(version))yield break;
            var workers=WorkerManager.Instance?.AllWorkers;
            if(workers==null)yield break;
            lineage=null;
            int n=0;
            foreach(var h in workers.Keys.ToArray())
            {
                if(!Valid(version))yield break;
                if(h==null || h.HasDisposed)continue;
                Dress(h);
                // Never build a town's worth of new faces in a single frame.
                if(++n%3==0)yield return null;
            }
            Logger.LogInfo("Village Looks applied. Residents="+n+" faces="+people.Values.Count(x=>x.Face!=null)+
                " adult outfits="+people.Values.Count(x=>x.Body!=null)+" inherited="+people.Values.Count(x=>x.Style.Blended));
        }
        private bool Valid(int version)=>generation==version && village!=null && ReferenceEquals(village,GlobalSaveController.CurrentVillageData);
        private void Queue(HumanoidInstance worker,bool ancestryChanged)
        {
            if(village==null || host==null || worker==null || worker.HasDisposed)return;
            if(ancestryChanged)lineage=null;
            pending[worker.UniqueId]=worker;
            if(scheduled)return;
            scheduled=true;host.StartCoroutine(Flush(generation));
        }
        private IEnumerator Flush(int version)
        {
            yield return null;yield return null;yield return null;
            if(!Valid(version))yield break;
            scheduled=false;
            var workers=pending.Values.ToArray();pending.Clear();
            int n=0;
            foreach(var h in workers)
            {
                if(!Valid(version))yield break;
                if(h==null || h.HasDisposed || !h.IsWorker())continue;
                Dress(h);
                if(++n%3==0)yield return null;
            }
        }
        private void Dress(HumanoidInstance h)
        {
            try
            {
                int id=h.UniqueId;
                Discard(id);
                var info=h.GetInfo();if(info==null)return;
                infos[info]=h;
                if(!faces.Value && !bodies.Value)return;
                var view=h.GetAgentView<HumanoidView>();
                if(view==null)return;
                bool helmet=false,armour=false,shirt=false,winter=false;
                foreach(var e in h.GetEquipment())
                {
                    if(e?.Blueprint==null)continue;
                    var slots=e.Blueprint.EquipmentSlots;
                    if((slots & EquipmentSlotType.Head)!=0)helmet=true;
                    if((slots & EquipmentSlotType.BodyArmor)!=0)armour=true;
                    if((slots & EquipmentSlotType.Body)!=0)
                    {
                        string key=e.Blueprint.GetID()??"";
                        winter=key=="winter_clothes" || key.EndsWith("_winter_clothes",StringComparison.Ordinal);
                        shirt=winter || key=="summer_clothes" || key.EndsWith("_summer_clothes",StringComparison.Ordinal);
                    }
                }
                bool canBody=bodies.Value && shirt && !armour && info.Age>=16 &&
                    (familyBody==null || !familyBody(id));
                bool canFace=faces.Value && !helmet;
                if(!canBody && !canFace)return;
                if(lineage==null)lineage=new Lineage(GlobalSaveController.CurrentVillageData.MapSeed,inherit.Value?parentLookup:null);
                var look=Look.TryFit(view,lineage.For(id),info.Age,canFace,canBody,winter,hair.Value,painted.Value);
                if(look!=null)people[id]=look;
            }
            catch(Exception e){Warn(e);}
        }
    }

    internal sealed class LookRunner : MonoBehaviour {}
}
