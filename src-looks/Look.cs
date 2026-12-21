using System;
using System.Collections.Generic;
using NSMedieval.View;
using UnityEngine;
using U=UnityEngine.Object;

namespace VillageLooks
{
    internal sealed class Look
    {
        internal readonly Features Style;
        internal GameObject Face,Body;
        private SkinnedMeshRenderer originalFace,originalBody;
        private Renderer originalHair,originalBeard,originalMoustache;
        private Texture2D palette;
        private Mesh headMesh,garment;
        private bool coveredHead,coveredBody;

        private Look(Features style){Style=style;}

        internal static Look TryFit(HumanoidView view,Features style,int age,bool drawFace,bool drawBody,bool winter,bool dressHair,bool paintFace)
        {
            SkinnedMeshRenderer source=null,head=null;
            foreach(var r in view.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if(r==null || !r.enabled || r.sharedMesh==null || r.sharedMaterial==null)continue;
                if(r.name=="Male" || r.name=="Female")source=r;
                else if(r.transform.parent!=null && r.transform.parent.name=="heads" &&
                    !r.forceRenderingOff && r.name.IndexOf("head",StringComparison.OrdinalIgnoreCase)>=0)head=r;
            }
            if(source==null || !source.sharedMaterial.HasProperty("_AlbedoTexture"))return null;
            bool woman=source.name=="Female";
            drawBody &= !source.forceRenderingOff;
            drawFace &= head!=null;
            if(!drawBody && !drawFace)return null;
            var joints=source.bones;
            var bind=new List<Matrix4x4>(joints.Length);
            source.sharedMesh.GetBindposes(bind);
            if(bind.Count!=joints.Length)return null;
            int n=Array.FindIndex(joints,x=>x!=null && x.name=="B_Neck");
            if(n<0)return null;
            var pivot=bind[n].inverse.MultiplyPoint3x4(Vector3.zero);
            if(!(pivot.y>1.4f && pivot.y<1.70f))return null;
            var result=new Look(style){originalFace=head,originalBody=source};
            try
            {
                result.palette=Pigments.Create(style,source,woman,age<16,winter);
                if(drawFace)
                {
                    var model=result.Face=new GameObject("VL_Portrait");
                    model.SetActive(false);model.layer=head.gameObject.layer;
                    model.transform.SetParent(joints[n],false);
                    model.transform.localRotation=bind[n].rotation;
                    Renderer selected=null,beard=null,moustache=null;
                    if(dressHair)
                    {
                        foreach(var hair in joints[n].GetComponentsInChildren<MeshRenderer>(false))
                        {
                            if(!hair.enabled || hair.forceRenderingOff)continue;
                            switch(hair.transform.parent?.name)
                            {
                                case "hairs": if(Portrait.Fits(hair.name))selected=hair;break;
                                case "beards": if(Portrait.FitsBeard(hair.name))beard=hair;break;
                                case "moustaches": if(Portrait.FitsStache(hair.name))moustache=hair;break;
                            }
                        }
                    }
                    result.headMesh=Portrait.Create(style,woman,age,selected?.name,beard?.name,moustache?.name,paintFace);
                    model.AddComponent<MeshFilter>().sharedMesh=result.headMesh;
                    var renderer=model.AddComponent<MeshRenderer>();
                    Pigments.Apply(renderer,source,result.palette);
                    result.coveredHead=true;
                    head.forceRenderingOff=true;
                    if(selected!=null){selected.forceRenderingOff=true;result.originalHair=selected;}
                    if(beard!=null){beard.forceRenderingOff=true;result.originalBeard=beard;}
                    if(moustache!=null){moustache.forceRenderingOff=true;result.originalMoustache=moustache;}
                    model.SetActive(true);
                }
                if(drawBody)
                {
                    var go=result.Body=new GameObject("VL_Clothes");
                    go.SetActive(false);go.layer=source.gameObject.layer;
                    go.transform.SetParent(source.transform,false);
                    result.garment=Clothes.Create(style,woman,winter,age<18,joints,bind.ToArray());
                    var renderer=go.AddComponent<SkinnedMeshRenderer>();
                    renderer.rootBone=source.rootBone;renderer.bones=joints;renderer.sharedMesh=result.garment;
                    var bounds=source.localBounds;
                    bounds.Expand(new Vector3(.10f,.04f,.14f));
                    renderer.localBounds=bounds;
                    Pigments.Apply(renderer,source,result.palette);
                    result.coveredBody=true;
                    source.forceRenderingOff=true;
                    go.SetActive(true);
                }
                return result;
            }
            catch{result.Clear();throw;}
        }

        internal void DropBody()
        {
            if(Body!=null){Body.SetActive(false);U.Destroy(Body);}
            if(garment!=null)U.Destroy(garment);
            if(coveredBody && originalBody!=null)originalBody.forceRenderingOff=false;
            coveredBody=false;Body=null;garment=null;
        }
        internal void Clear()
        {
            DropBody();
            if(Face!=null){Face.SetActive(false);U.Destroy(Face);}
            if(headMesh!=null)U.Destroy(headMesh);
            if(coveredHead && originalFace!=null)originalFace.forceRenderingOff=false;
            if(originalHair!=null)originalHair.forceRenderingOff=false;
            if(originalBeard!=null)originalBeard.forceRenderingOff=false;
            if(originalMoustache!=null)originalMoustache.forceRenderingOff=false;
            originalHair=originalBeard=originalMoustache=null;
            if(palette!=null)U.Destroy(palette);
            coveredHead=false;Face=null;headMesh=null;palette=null;
        }
    }
}
