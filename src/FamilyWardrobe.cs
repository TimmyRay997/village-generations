#if VG_WARDROBE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NSMedieval;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.View;
using UnityEngine;
using U = UnityEngine.Object;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private readonly Dictionary<int,Outfit> outfits=new Dictionary<int,Outfit>();
        private readonly HashSet<int> visibleOutfits=new HashSet<int>();
        private readonly List<int> staleOutfits=new List<int>();
        private readonly HashSet<int> wardrobePending=new HashSet<int>();
        private readonly Dictionary<(int,OutfitCut,bool,int),PatternAsset> patterns=new Dictionary<(int,OutfitCut,bool,int),PatternAsset>();
        private long nextOutfitMinute=long.MaxValue;
        private bool outfitWarningLogged;

        private static long OutfitMinute()
        {
            var date=WorldDate.Current;
            return OutfitTiming.Minute(date.DaysTotal,date.MinutesSinceDay,date.MinutesInDay);
        }

        private int OutfitStage(Pregnancy p,long now,out long next)
        {
            long beginning=p.BeganDay ?? (p.LatePregnancyDay.HasValue ?
                2L*p.LatePregnancyDay.Value-p.DueDay : p.DueDay-Math.Max(1L,GestationDays.Value));
            return OutfitTiming.Stage(beginning,p.DueDay,now,WorldDate.Current.MinutesInDay,out next);
        }

        private void ScheduleOutfits(SaveState state)
        {
            nextOutfitMinute=long.MaxValue;
            if(!maternityOutfits.Value || state==null || state.Pregnancies.Count==0)return;
            long now=OutfitMinute();
            foreach(var p in state.Pregnancies)
            {
                if(p==null)continue;
                OutfitStage(p,now,out long next);
                if(next<nextOutfitMinute)nextOutfitMinute=next;
            }
        }

        // Called by the existing throttled calendar check. No extra Update loop,
        // lookup of villagers, or animation sampling between visual milestones.
        internal void RefreshOutfitsIfDue()
        {
            if(nextOutfitMinute==long.MaxValue || !GameplayEnabled || !settlementLoaded ||
                !maternityOutfits.Value || runtimeState==null || OutfitMinute()<nextOutfitMinute)return;
            nextOutfitMinute=long.MaxValue;
            RefreshCurrentBodies();
        }

        private sealed class PatternAsset
        {
            internal (int,OutfitCut,bool,int) Key;
            internal Mesh Mesh;
            internal int Users;
        }

        private sealed class Outfit
        {
            internal HumanoidInstance Actor;
            internal SkinnedMeshRenderer Body;
            internal Mesh Original;
            internal GameObject Garment;
            internal Texture2D Palette;
            internal PatternAsset Asset;
            internal Transform Neck;
            internal List<Renderer> HiddenParts;
            internal Vector3 Before,After;
            internal int Age;
            internal bool Covered;
            internal bool CoversArmour;
            internal bool PoseEnabled;

            internal void HidePart(Renderer part)
            {
                if(part==null || part.forceRenderingOff || part==Body)return;
                if(HiddenParts==null)HiddenParts=new List<Renderer>(2);
                HiddenParts.Add(part);
                part.forceRenderingOff=true;
            }

            internal void SetAge(int age)
            {
                Age=age;
                if(Neck==null)return;
                // Local X is vertical on these rigs. Keep the young face broad
                // without stretching the adult chin. Hair is on the same parent.
                float t=(age-1f)/15f;
                var infant=new Vector3(1.27f,1.35f,1.50f);
                After=Vector3.Scale(Before,Vector3.Lerp(infant,Vector3.one,t));
                Neck.localScale=After;
            }

            internal void Release(Plugin owner)
            {
                if(Garment!=null){Garment.SetActive(false);U.Destroy(Garment);}
                if(Covered && Body!=null)Body.forceRenderingOff=false;
                if(HiddenParts!=null)foreach(var part in HiddenParts)
                    if(part!=null)part.forceRenderingOff=false;
                if(Neck!=null && (Neck.localScale-After).sqrMagnitude<.000001f)Neck.localScale=Before;
                if(Palette!=null)U.Destroy(Palette);
                if(Asset!=null && --Asset.Users==0)
                {
                    owner.patterns.Remove(Asset.Key);
                    if(Asset.Mesh!=null)U.Destroy(Asset.Mesh);
                }
            }
        }

        // The spelling of this private dictionary differs from the name of the
        // public AdditionalEquipment method. Read only the BodyArmor entry.
        private static readonly FieldInfo AdditionalParts=
            AccessTools.Field(typeof(HumanoidBodyPreview),"additionalEqupiments") ??
            AccessTools.Field(typeof(HumanoidBodyPreview),"additionalEquipments");

        private static void HideArmourParts(Outfit item,HumanoidBodyPreview preview)
        {
            if(AdditionalParts==null || preview==null ||
                !(AdditionalParts.GetValue(preview) is Dictionary<EquipmentSlotType,List<GameObject>> parts))
                throw new InvalidOperationException("The armour attachments on this game version cannot be identified.");
            if(!parts.TryGetValue(EquipmentSlotType.BodyArmor,out var groups) || groups==null)return;
            foreach(var group in groups)
            {
                if(group==null)continue;
                foreach(var r in group.GetComponentsInChildren<Renderer>(true))
                    if(r is MeshRenderer || r is SkinnedMeshRenderer)item.HidePart(r);
            }
        }

        private static bool CasualOutfit(HumanoidInstance worker,bool child,bool cover,out bool winter,out bool armoured)
        {
            winter=false;
            armoured=false;
            bool shirt=false;
            var equipment=worker.GetEquipment();
            if(equipment==null)return false;
            foreach(var item in equipment)
            {
                var blueprint=item?.Blueprint;
                if(blueprint==null)continue;
                var slots=blueprint.EquipmentSlots;
                if((slots & EquipmentSlotType.BodyArmor)!=0)
                {
                    if(child || !cover)return false;
                    armoured=true;
                    continue;
                }
                if(child && (slots & EquipmentSlotType.Head)!=0)return false;
                if((slots & EquipmentSlotType.Body)==0)continue;
                string id=blueprint.GetID();
                if(String.IsNullOrEmpty(id))return false;
                winter=id=="winter_clothes" || id.EndsWith("_winter_clothes",StringComparison.Ordinal);
                if(!winter && id!="summer_clothes" && !id.EndsWith("_summer_clothes",StringComparison.Ordinal))return false;
                shirt=true;
            }
            // Newborns may not own a shirt. This smock is cosmetic and grants no protection.
            return shirt || child || (armoured && cover);
        }

        private void UpdateOutfit(HumanoidInstance worker,int age,Pregnancy pregnancy)
        {
            int id=worker.UniqueId;
            try
            {
                bool child=age>=1 && age<16 && pregnancy==null;
                if(child ? !childOutfits.Value : (!maternityOutfits.Value || pregnancy==null))return;
                int stage=child?0:OutfitStage(pregnancy,OutfitMinute(),out _);
                bool cover=!child && maternityOverArmor.Value;
                if(!child && stage==0 && !cover)return;
                if(wardrobePending.Contains(id) || worker.HasDisposed ||
                    !CasualOutfit(worker,child,cover,out bool winter,out bool armoured))return;
                bool pose=!child && stage>0 && maternityPose.Value;
                int size=child?1:DressSize(id);
                OutfitCut cut=child ? ChildCut(age) : stage==0?OutfitCut.Early :
                    stage==1?OutfitCut.Expecting:OutfitCut.Late;
                var view=worker.GetAgentView<HumanoidView>();
                if(view==null)return;
                visibleOutfits.Add(id);
                if(outfits.TryGetValue(id,out var item))
                {
                    if(item.Garment!=null && item.Body!=null && item.Body.sharedMesh==item.Original &&
                        item.Body.transform.IsChildOf(view.transform) && item.Asset.Key.Item2==cut &&
                        item.Asset.Key.Item3==winter && item.Asset.Key.Item4==size &&
                        item.CoversArmour==armoured && item.PoseEnabled==pose)
                    {
                        if(child && item.Age!=age)item.SetAge(age);
                        return;
                    }
                    ForgetOutfit(id);
                }
                // Ask a cooperating body mod to yield only when a family outfit
                // will be shown. Faces remain independent in both directions.
                ReportOwnership(worker,true);
                foreach(var renderer in view.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if(renderer.name!="Female" && !(child && renderer.name=="Male"))continue;
                    if(!renderer.enabled || renderer.forceRenderingOff || renderer.sharedMesh==null ||
                        renderer.sharedMaterial==null || !renderer.sharedMaterial.HasProperty("_AlbedoTexture"))continue;
                    outfits.Add(id,MakeOutfit(renderer,view,id,age,child,cut,winter,armoured,pose,size));
                    break;
                }
                if(!outfits.ContainsKey(id))ReportOwnership(worker,false);
            }
            catch(Exception e)
            {
                ForgetOutfit(id);
                ReportOwnership(worker,false);
                if(!outfitWarningLogged) Logger.LogWarning("Outfit skipped, original appearance retained. "+e.GetBaseException().Message);
                outfitWarningLogged=true;
            }
        }

        private static OutfitCut ChildCut(int age)
        {
            if(age<4)return OutfitCut.Smock;
            return age<10?OutfitCut.Tunic:OutfitCut.Apprentice;
        }

        private Outfit MakeOutfit(SkinnedMeshRenderer body,HumanoidView view,int id,int age,bool child,
            OutfitCut cut,bool winter,bool armoured,bool pose,int size)
        {
            var item=new Outfit { Actor=view.HumanoidInstance,Body=body,Original=body.sharedMesh,Age=age,CoversArmour=armoured,PoseEnabled=pose };
            try
            {
                var joints=body.bones;
                var key=(item.Original.GetInstanceID(),cut,winter,size);
                if(!patterns.TryGetValue(key,out var pattern))
                {
                    pattern=new PatternAsset{Key=key,Mesh=OutfitPattern.Make(item.Original,joints,cut,winter,size)};
                    patterns.Add(key,pattern);
                }
                item.Asset=pattern;pattern.Users++;
                var go=item.Garment=new GameObject("VG_Outfit_"+cut);
                go.SetActive(false);
                go.layer=body.gameObject.layer;
                go.transform.SetParent(body.transform,false);
                var r=go.AddComponent<SkinnedMeshRenderer>();
                r.rootBone=body.rootBone;
                r.bones=joints;
                r.sharedMesh=pattern.Mesh;
                var bounds=body.localBounds;
                if(!child)bounds.Expand(new Vector3(.06f,.06f,.24f));
                r.localBounds=bounds;
                r.sharedMaterial=body.sharedMaterial;
                r.shadowCastingMode=body.shadowCastingMode;
                r.receiveShadows=body.receiveShadows;
                var old=new MaterialPropertyBlock();
                body.GetPropertyBlock(old);
                item.Palette=OutfitPattern.Palette(old,id,cut,winter);
                var props=new MaterialPropertyBlock();
                props.SetTexture("_AlbedoTexture",item.Palette);
                props.SetColor("_primary_color",Color.white);
                props.SetColor("_secondary_color",Color.white);
                props.SetColor("_HairColor",Color.white);
                props.SetColor("_SkinColor",Color.white);
                props.SetFloat("_HeadMaskAmount",0f);
                r.SetPropertyBlock(props);
                if(child)
                {
                    foreach(var joint in joints)
                    {
                        if(joint==null || joint.name!="B_Neck")continue;
                        // Both hair and face follow the neck on the two native rigs.
                        item.Neck=joint;
                        item.Before=joint.localScale;
                        item.SetAge(age);
                        break;
                    }
                    if(cut==OutfitCut.Smock)
                    {
                        foreach(var joint in joints)
                        {
                            if(joint==null || joint.name!="B_Spine")continue;
                            foreach(Transform accessory in joint)
                            {
                                if(!accessory.name.EndsWith("_side_pouch",StringComparison.Ordinal))continue;
                                item.HidePart(accessory.GetComponent<MeshRenderer>());
                            }
                            break;
                        }
                    }
                }
                if(armoured)HideArmourParts(item,view.BodyPreview);
                if(pose)go.AddComponent<MaternityGesture>().Bind(view,r,joints,cut==OutfitCut.Late,size);
                item.Covered=true;
                body.forceRenderingOff=true;
                go.SetActive(true);
                return item;
            }
            catch {item.Release(this);throw;}
        }

        private void ForgetOutfit(int id)
        {
            if(!outfits.TryGetValue(id,out var item))return;
            outfits.Remove(id);
            item.Release(this);
            ReportOwnership(item.Actor,false);
        }

        // Only respond to the live actor. Inventory, portrait and character editor
        // previews also dispatch the game's equipment events.
        internal void ClothesChanged(HumanoidBodyPreview preview)
        {
            if(!GameplayEnabled || !settlementLoaded || runtimeState==null ||
                (!childOutfits.Value && !maternityOutfits.Value) || preview==null || !preview.isActiveAndEnabled)return;
            var worker=preview.HumanoidInstance;
            if(worker==null || worker.HasDisposed)return;
            int id=worker.UniqueId;
            string key=GetStableWorkerId(worker);
            if(!outfits.ContainsKey(id) && !pregnantIds.Contains(key) &&
                !(childOutfits.Value && worker.GetInfo().Age<16 && runtimeState.FamilyLinks.Exists(x=>x.ChildId==key)))return;
            var view=worker.GetAgentView<HumanoidView>();
            if(view==null || !ReferenceEquals(preview,view.BodyPreview))return;
            ForgetOutfit(id);
            if(!wardrobePending.Add(id))return;
            var host=controlsHost==null ? null : controlsHost.GetComponent<VillageGenerationsMenu>();
            MonoBehaviour runner=host!=null?(MonoBehaviour)host:view;
            runner.StartCoroutine(FinishDressing(view,worker,runtimeState,id,key));
        }

        private IEnumerator FinishDressing(HumanoidView view,HumanoidInstance worker,SaveState state,int id,string key)
        {
            yield return null;
            yield return null;
            if(!ReferenceEquals(state,runtimeState))yield break;
            wardrobePending.Remove(id);
            if(!GameplayEnabled || !settlementLoaded || view==null || worker.HasDisposed || state.HandledLosses.Contains(key) ||
                !ReferenceEquals(view.HumanoidInstance,worker))yield break;
            int age=state.FamilyLinks.Exists(x=>x.ChildId==key)?worker.GetInfo().Age:16;
            UpdateOutfit(worker,age,state.Pregnancies.Find(p=>p.MotherId==key));
        }

        private void PruneOutfits()
        {
            staleOutfits.Clear();
            foreach(var id in outfits.Keys)
                if(!visibleOutfits.Contains(id))staleOutfits.Add(id);
            foreach(var id in staleOutfits)ForgetOutfit(id);
        }

        private void ClearOutfits()
        {
            nextOutfitMinute=long.MaxValue;
            wardrobePending.Clear();
            visibleOutfits.Clear();
            PruneOutfits();
        }
    }
}
#endif
