#if VG_NEXT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NSMedieval;
using NSMedieval.State;
using NSMedieval.View;
using UnityEngine;

namespace VillageGenerations
{
#if !VG_WARDROBE
    public sealed partial class Plugin
    {
        private readonly HashSet<int> wardrobePending=new HashSet<int>();

        private void ForgetPregnancyMesh(int id)
        {
            if(!pregnancyMeshes.TryGetValue(id,out var old)) return;
            pregnancyMeshes.Remove(id);
            old.Restore();
        }

        internal void ClothesChanged(HumanoidBodyPreview preview)
        {
            if(!HasActivePregnancies || !summerBump.Value || preview==null || !preview.isActiveAndEnabled) return;
            var worker=preview.HumanoidInstance;
            if(worker==null || !pregnantIds.Contains(GetStableWorkerId(worker))) return;
            var view=worker.GetAgentView<HumanoidView>();
            if(view==null || !ReferenceEquals(preview,view.BodyPreview)) return;
            ForgetPregnancyMesh(worker.UniqueId);
            if(wardrobePending.Add(worker.UniqueId))
            {
                var host=controlsHost==null ? null : controlsHost.GetComponent<VillageGenerationsMenu>();
                MonoBehaviour runner=host!=null ? (MonoBehaviour)host : view;
                runner.StartCoroutine(AfterOutfit(view,worker,runtimeState));
            }
        }

        private IEnumerator AfterOutfit(HumanoidView view,HumanoidInstance worker,SaveState state)
        {
            // Multiple parts of the same outfit can change together. Wait for the
            // game to finish its property block before reading the new material.
            int id=worker.UniqueId;
            yield return null;
            yield return null;
            if(!ReferenceEquals(state,runtimeState)) yield break;
            wardrobePending.Remove(id);
            if(view==null || !GameplayEnabled || !summerBump.Value || state==null ||
                !ReferenceEquals(view.HumanoidInstance,worker) || worker.HasDisposed) yield break;
            try
            {
                string key=GetStableWorkerId(worker);
                var p=state.Pregnancies.Find(entry=>entry.MotherId==key);
                if(p!=null) ApplyPregnancyMesh(worker,p,WorldDate.Current.DaysTotal);
            }
            catch(Exception e)
            {
                if(!visualWarningLogged) Logger.LogWarning("Outfit preview unavailable. "+e.GetBaseException().Message);
                visualWarningLogged=true;
            }
        }

        // The shipping body is often non-readable. Make an independent cap using
        // only a transient baked pose for the visible fabric's UV coordinates.
        // Its transform follows the spine. No per-frame vertex work or polling.
        private static PregnancyMesh CreateSummerCloth(SkinnedMeshRenderer body,Transform root,int stage,float panel=0.075f)
        {
            Transform pelvis=null,spine=null,upper=null,leftShoulder=null,rightShoulder=null;
            foreach(var bone in body.bones)
            {
                if(bone==null) continue;
                if(bone.name=="B_Pelvis") pelvis=bone;
                if(bone.name=="B_Spine") spine=bone;
                if(bone.name=="B_Spine1") upper=bone;
                if(bone.name=="B_L_Clavicle") leftShoulder=bone;
                if(bone.name=="B_R_Clavicle") rightShoulder=bone;
            }
            if(spine==null || pelvis==null || upper==null || body.sharedMaterial==null || !body.enabled) return null;
            Vector3 up=(upper.position-pelvis.position).normalized;
            // A sleeping or kneeling character's torso may face away from its
            // movement direction. Build the axes in the current pose.
            Vector3 across=leftShoulder!=null && rightShoulder!=null
                ? rightShoulder.position-leftShoulder.position : root.right;
            Vector3 right=Vector3.ProjectOnPlane(across,up).normalized;
            if(up.sqrMagnitude<0.98f || right.sqrMagnitude<0.98f) return null;
            Vector3 forward=Vector3.Cross(right,up).normalized;
            var baked=new Mesh();
            Mesh shape=null;
            GameObject cloth=null;
            bool success=false;
            try
            {
                body.BakeMesh(baked);
                var vertices=baked.vertices;
                var triangles=baked.triangles;
                var uv=baked.uv;
                if(vertices.Length==0 || uv.Length!=vertices.Length) return null;
                cloth=new GameObject("VG_SummerCloth");
                cloth.SetActive(false);
                cloth.layer=body.gameObject.layer;
                cloth.transform.SetParent(spine,false);
                cloth.transform.position=Vector3.Lerp(pelvis.position,upper.position,0.32f);
                cloth.transform.rotation=Quaternion.LookRotation(forward,up);
                var transformToCloth=cloth.transform.worldToLocalMatrix*body.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++) vertices[i]=transformToCloth.MultiplyPoint3x4(vertices[i]);
                shape=ShapeCloth(vertices,triangles,uv,stage,panel);
                if(shape==null) return null;
                cloth.AddComponent<MeshFilter>().sharedMesh=shape;
                var renderer=cloth.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=body.sharedMaterial;
                var colors=new MaterialPropertyBlock();
                body.GetPropertyBlock(colors);
                renderer.SetPropertyBlock(colors);
                renderer.shadowCastingMode=body.shadowCastingMode;
                renderer.receiveShadows=body.receiveShadows;
                cloth.SetActive(true);
                success=true;
                return new PregnancyMesh{Renderer=body,Original=body.sharedMesh,Modified=shape,Stage=stage,Cloth=cloth};
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
                if(!success)
                {
                    if(shape!=null) UnityEngine.Object.Destroy(shape);
                    if(cloth!=null) UnityEngine.Object.Destroy(cloth);
                }
            }
        }

        private static Mesh ShapeCloth(Vector3[] source,int[] faces,Vector2[] fabric,int stage,float panel)
        {
            const int around=20,rings=6;
            const float edge=0.005f;
            float width=stage==1?0.132f:0.153f;
            float height=stage==1?0.179f:0.208f;
            float depth=stage==1?0.152f:0.201f;
            var candidates=new List<int>(80);
            for(int i=0;i+2<faces.Length;i+=3)
            {
                Vector3 p=source[faces[i]],q=source[faces[i+1]],r=source[faces[i+2]];
                Vector3 c=(p+q+r)/3f;
                if(c.z<0.005f || c.z>0.20f || Math.Abs(c.x)>0.21f || Math.Abs(c.y)>0.245f) continue;
                candidates.Add(i);
            }
            // Sample the front of the garment, skipping hands and back faces.
            bool Sample(float x,float y,out Vector2 result)
            {
                result=Vector2.zero;
                float cost=Single.MaxValue;
                foreach(int i in candidates)
                {
                    int a=faces[i],b=faces[i+1],c=faces[i+2];
                    Vector3 p=source[a],q=source[b]-p,r=source[c]-p;
                    float det=q.x*r.y-q.y*r.x;
                    if(Math.Abs(det)<0.000001f) continue;
                    float v=((x-p.x)*r.y-(y-p.y)*r.x)/det;
                    float w=(q.x*(y-p.y)-q.y*(x-p.x))/det;
                    float u=1-v-w;
                    if(u< -0.001f || v< -0.001f || w< -0.001f) continue;
                    float z=p.z+v*q.z+w*r.z;
                    if(z<0.009f || z>0.17f) continue;
                    float delta=Math.Abs(z-0.085f);
                    if(delta>=cost) continue;
                    result=u*fabric[a]+v*fabric[b]+w*fabric[c];
                    cost=delta;
                }
                return cost<Single.MaxValue;
            }
            var pos=new Vector3[1+rings*around];
            var uv=new Vector2[pos.Length];
            var indices=new int[3*around*(1+(rings-1)*2)];
            // Pull fabric from a single panel away from the belt. Projecting across
            // several UV islands creates spurious stripes through the abdomen.
            if(!Sample(0,panel,out uv[0])) return null;
            // Five probes are enough for a continuous swatch. Never interpolate
            // across a large UV discontinuity into the belt or a skin panel.
            Vector2 Axis(float x,float y)
            {
                if(!Sample(x,panel+y,out var to) || !Sample(-x,panel-y,out var from)) return Vector2.zero;
                if((to-uv[0]).sqrMagnitude>.0025f || (from-uv[0]).sqrMagnitude>.0025f) return Vector2.zero;
                return (to-from)*.5f;
            }
            Vector2 horizontal=Axis(.026f,0),vertical=Axis(0,.019f);
            pos[0]=new Vector3(0,0,depth);
            int index=0;
            for(int ring=1;ring<=rings;ring++)
            {
                float latitude=(float)(ring*(Math.PI*0.5)/rings);
                float radius=Mathf.Sin(latitude);
                float z=edge+(depth-edge)*Mathf.Cos(latitude);
                for(int k=0;k<around;k++)
                {
                    float angle=2f*Mathf.PI*k/around;
                    float y=height*radius*Mathf.Sin(angle);
                    float x=width*radius*Mathf.Cos(angle)*(1f-y*0.58f);
                    int j=1+(ring-1)*around+k;
                    int next=1+(ring-1)*around+(k+1)%around;
                    float drape=Mathf.Clamp01(-y/height);
                    pos[j]=new Vector3(x,y,z+drape*drape*0.061f);
                    uv[j]=uv[0]+horizontal*(x/width)+vertical*(y/height);
                    indices[index++]=ring==1?0:j-around;
                    indices[index++]=j;
                    indices[index++]=next;
                    if(ring>1)
                    {
                        indices[index++]=j-around;
                        indices[index++]=next;
                        indices[index++]=next-around;
                    }
                }
            }
            var resultMesh=new Mesh{name="VG_SummerCloth_"+stage,vertices=pos,uv=uv,triangles=indices};
            resultMesh.RecalculateNormals();
            // Blend side-facing normals into the flatter cloth. Otherwise the
            // character shader draws a bright rim across the front of the dress.
            var normals=resultMesh.normals;
            for(int i=0;i<normals.Length;i++)
                normals[i]=Vector3.Lerp(normals[i],Vector3.forward,.44f).normalized;
            resultMesh.normals=normals;
            resultMesh.RecalculateBounds();
            return resultMesh;
        }
    }

#endif
    [HarmonyPatch]
    internal static class ChangingClothesPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HumanoidBodyPreview),nameof(HumanoidBodyPreview.EquipItem));
            yield return AccessTools.Method(typeof(HumanoidBodyPreview),nameof(HumanoidBodyPreview.DropItem));
        }
#if VG_WARDROBE
        private static void Postfix(HumanoidBodyPreview __instance,NSMedieval.Model.Equipment __0)
        {
            const NSMedieval.Types.EquipmentSlotType clothing=NSMedieval.Types.EquipmentSlotType.Body |
                NSMedieval.Types.EquipmentSlotType.BodyArmor | NSMedieval.Types.EquipmentSlotType.Head;
            // Work tools and weapons can change several times per task.
            if(__0==null || (__0.EquipmentSlots & clothing)==0)return;
#else
        private static void Postfix(HumanoidBodyPreview __instance)
        {
#endif
            try { Plugin.Instance?.ClothesChanged(__instance); }
            catch(Exception e) { Plugin.Instance?.LogPatchError("Clothing change failed: "+e.Message); }
        }
    }
}
#endif
