using System;
using System.Collections.Generic;
using UnityEngine;
using U=UnityEngine.Object;

namespace VillageLooks
{
    internal enum Ink
    {
        Skin, Jaw, Cheek, Ear, Lip, Mouth, White, Iris, Pupil, Brow, Lash, Light,
        Linen, Fabric, Side, Border, Boot, Sole, Cuff, Bronze, Shirt, Trouser, Thread, Spark,
        Hair, Root, Wave, Glint, Count
    }

    internal static class Pigments
    {
        private static Color C(int rgb)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        private static Color Tone(Color c,int tint,float amount)=>Color.Lerp(c,C(tint),amount);
        private static readonly int[] wool={0x8B4F46,0x597C78,0x687D96,0x9E7444,0x747550,0x8C6D85,0x405D71,0x984E5E};
        private static readonly int[] iris={0x467368,0x8B6540,0x587D91,0x716C44,0x66442F};
        internal static Texture2D Create(Features f,SkinnedMeshRenderer body,bool female,bool young,bool winter)
        {
            var source=new MaterialPropertyBlock();body.GetPropertyBlock(source);
            var skin=source.GetColor("_SkinColor");
            var hair=source.GetColor("_HairColor");
            if(skin.a<.1f)skin=C(0xCD9677);
            if(hair.a<.1f)hair=C(0x754F34);
            var color=new Color[(int)Ink.Count];
            void Set(Ink i,Color c){c.a=1f;color[(int)i]=c;}
            var cloth=C(wool[(int)(f.Seed%8u)]);
            var primary=source.GetColor("_primary_color");
            if(primary.a>.1f && primary.maxColorComponent>.18f)
                cloth=Color.Lerp(cloth,primary,.13f);
            if(winter)cloth=Tone(cloth,0x23252C,.15f);
            Set(Ink.Skin,skin);
            float warmth=Mathf.Clamp(skin.maxColorComponent*1.35f,.2f,1f);
            Set(Ink.Jaw,skin*new Color(.97f,.945f,.94f));
            Set(Ink.Cheek,Tone(skin,0xBD6455,warmth*(young?.14f:female?.10f:.055f)));
            Set(Ink.Ear,Tone(skin,0xA35A48,warmth*.22f));
            Set(Ink.Lip,Tone(skin,0x9A4441,Mathf.Max(.45f,warmth)*(young?.30f:female?.57f:.33f)));
            Set(Ink.Mouth,Tone(skin,0x542B2C,.78f));
            Set(Ink.White,Tone(skin,0xF9EEE1,.78f));
            Set(Ink.Iris,C(iris[f.Value(Trait.Iris)*5/256]));
            Set(Ink.Pupil,C(0x27201F));
            Set(Ink.Brow,Tone(hair,0x372720,.64f));
            Set(Ink.Lash,Tone(hair,0x261E1F,.85f));
            Set(Ink.Light,skin*1.036f);
            Set(Ink.Spark,C(0xFFF9E5));
            Set(Ink.Hair,hair);
            Set(Ink.Root,hair*new Color(.72f,.68f,.65f));
            Set(Ink.Wave,hair*.9f);
            Set(Ink.Glint,Tone(hair,0xF5D4A4,.087f));
            Set(Ink.Linen,C(0xE5D6B8));Set(Ink.Fabric,cloth);
            Set(Ink.Side,Tone(cloth,0x171C20,.17f));Set(Ink.Border,Tone(cloth,0x1C1B22,.40f));
            Set(Ink.Boot,C(0x644330));Set(Ink.Sole,C(0x392722));Set(Ink.Cuff,C(0x976441));
            Set(Ink.Bronze,C(0xD5A562));Set(Ink.Shirt,winter?C(0xBFB298):C(0xDBCCAE));
            Set(Ink.Trouser,C(0x685946));Set(Ink.Thread,C(0xDFBA83));
            var map=new Texture2D(color.Length,1,TextureFormat.RGBA32,false)
              {name="VL_ClothAndComplexion",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point};
            try{map.SetPixels(color);map.Apply(false,true);return map;}
            catch{U.Destroy(map);throw;}
        }

        internal static void Apply(Renderer target,Renderer origin,Texture2D palette)
        {
            target.sharedMaterial=origin.sharedMaterial;
            var block=new MaterialPropertyBlock();
            block.SetTexture("_AlbedoTexture",palette);
            block.SetFloat("_HeadMaskAmount",0f);block.SetFloat("_reflection_amount",0f);
            block.SetColor("_primary_color",Color.white);block.SetColor("_secondary_color",Color.white);
            block.SetColor("_SkinColor",Color.white);block.SetColor("_HairColor",Color.white);
            target.SetPropertyBlock(block);
            target.shadowCastingMode=origin.shadowCastingMode;
            target.receiveShadows=origin.receiveShadows;
        }
    }

    // Flat normals are shared within a cloth panel, never between hard folds.
    internal abstract class Sculpture
    {
        protected struct V
        {
            public Vector3 p;
            public BoneWeight w;
            public V(Vector3 where,BoneWeight weights){p=where;w=weights;}
            public V(Vector3 where){p=where;w=default;}
        }

        protected readonly List<Vector3> pos=new List<Vector3>(1700),smooth=new List<Vector3>(1700);
        private readonly List<Vector2> uv=new List<Vector2>(1700);
        private readonly List<BoneWeight> weights=new List<BoneWeight>(1700);
        private readonly List<int> tris=new List<int>(2400);
        private readonly bool deform;
        protected Sculpture(bool skin){deform=skin;}

        private void Add(V p,Vector3 n,Ink color)
        {
            pos.Add(p.p);smooth.Add(n);
            uv.Add(new Vector2(((int)color+.5f)/(int)Ink.Count,.5f));
            if(deform)weights.Add(p.w);
        }
        protected void Face(V a,V b,V c,V d,Ink paint)
        {
            Vector3 n=(Vector3.Cross(c.p-a.p,d.p-b.p)*1000f).normalized;
            if(n.sqrMagnitude<.5f)return;
            int k=pos.Count;
            Add(a,n,paint);Add(b,n,paint);Add(c,n,paint);Add(d,n,paint);
            tris.Add(k);tris.Add(k+1);tris.Add(k+2);
            tris.Add(k);tris.Add(k+2);tris.Add(k+3);
        }
        protected void Triangle(V a,V b,V c,Ink paint)
        {
            Vector3 n=(Vector3.Cross(b.p-a.p,c.p-a.p)*1000f).normalized;
            if(n.sqrMagnitude<.5f)return;
            int k=pos.Count;
            Add(a,n,paint);Add(b,n,paint);Add(c,n,paint);
            tris.Add(k);tris.Add(k+1);tris.Add(k+2);
        }
        protected void Sew(V[] a,V[] b,Ink paint)
        {
            for(int i=0;i<a.Length;i++){int j=(i+1)%a.Length;Face(a[i],a[j],b[j],b[i],paint);}
        }
        protected void Lid(V[] row,Ink paint,bool top)
        {
            for(int i=1;i<row.Length-1;i++)
                Triangle(row[0],row[top?i:i+1],row[top?i+1:i],paint);
        }
        protected Mesh Finish(string name,Matrix4x4[] bindposes=null)
        {
            if(pos.Count==0 || pos.Count>4800)throw new InvalidOperationException("Unsupported "+name+" geometry");
            var mesh=new Mesh{name=name};
            try
            {
                mesh.SetVertices(pos);mesh.SetNormals(smooth);mesh.SetUVs(0,uv);mesh.SetTriangles(tris,0);
                if(deform){mesh.bindposes=bindposes;mesh.boneWeights=weights.ToArray();}
                mesh.RecalculateBounds();
                return mesh;
            }
            catch{U.Destroy(mesh);throw;}
        }
    }
}
