#if VG_WARDROBE
using System;
using System.Collections.Generic;
using UnityEngine;

namespace VillageGenerations
{
    internal enum OutfitCut { None, Smock, Tunic, Apprentice, Early, Expecting, Late }

    // Newly authored geometry. The game supplies only the joint names, transform
    // palette and current animation. No source vertices, UVs or textures needed.
    internal sealed partial class OutfitPattern
    {
        private enum Dye { Linen, Shade, Weave, Hem, Cord, Leather, Legging, Skin, Trim, Wool, Metal, Shadow, Skirt, Count }
        private struct Point
        {
            public Vector3 Pos;
            public BoneWeight Weight;
            public Point(Vector3 pos,BoneWeight weight) { Pos=pos;Weight=weight; }
        }

        private readonly Dictionary<string,int> bones=new Dictionary<string,int>(StringComparer.Ordinal);
        private readonly List<Matrix4x4> rest=new List<Matrix4x4>(56);
        private readonly List<Vector3> pos=new List<Vector3>(1800);
        private readonly List<Vector2> uv=new List<Vector2>(1800);
        private readonly List<int> triangles=new List<int>(2600);
        private readonly List<BoneWeight> weights=new List<BoneWeight>(1800);
        private readonly List<Vector3> normals=new List<Vector3>(1800);

        private readonly OutfitCut cut;
        private readonly bool winter;
        private readonly int pelvis,spine,mid,chest,neck;
        private readonly Vector3 hip,waist,rib,shoulder,throat;

        private int Bone(string label)
        {
            if (bones.TryGetValue("B_"+label,out var index))return index;
            throw new InvalidOperationException("Unsupported rig, missing "+label);
        }
        private Vector3 Anchor(int bone) => rest[bone].inverse.MultiplyPoint3x4(Vector3.zero);
        private static BoneWeight W(int joint) => new BoneWeight { boneIndex0=joint,weight0=1f };
        private static BoneWeight W(int a,int b,float blend)
        {
            if (blend<=0f)return W(a);
            if (blend>=1f)return W(b);
            if (blend>.5f)return new BoneWeight {boneIndex0=b,boneIndex1=a,weight0=blend,weight1=1f-blend};
            return new BoneWeight {boneIndex0=a,boneIndex1=b,weight0=1f-blend,weight1=blend};
        }

        private OutfitPattern(Mesh body, Transform[] joints, OutfitCut design,bool cold)
        {
            cut=design;winter=cold;
            body.GetBindposes(rest);
            if (rest.Count!=joints.Length || rest.Count==0) throw new InvalidOperationException("Mismatched joint palette.");
            for(int i=0;i<joints.Length;i++)
                if(joints[i]!=null)bones[joints[i].name]=i;
            pelvis=Bone("Pelvis");spine=Bone("Spine");mid=Bone("Spine1");chest=Bone("Spine2");neck=Bone("Neck");
            hip=Anchor(pelvis);waist=Anchor(spine);rib=Anchor(mid);shoulder=Anchor(chest);throat=Anchor(neck);
            // Reject unrelated skeletons. Clothing is fitted in metres, feet at y=0.
            if(!(hip.y>.74f && hip.y<1.10f && shoulder.y>1.16f && shoulder.y<1.48f &&
                throat.y>1.38f && throat.y<1.78f && Anchor(Bone("R_UpperArm")).x>.12f))
                throw new InvalidOperationException("Unsupported human proportions.");
        }

        internal static Mesh Make(Mesh body,Transform[] joints,OutfitCut cut,bool winter,int size)
        {
            var p=new OutfitPattern(body,joints,cut,winter);
            if(cut==OutfitCut.Early || cut==OutfitCut.Expecting || cut==OutfitCut.Late)p.Apron(size);else p.Child();
            if(p.pos.Count<3 || p.pos.Count>12000)throw new InvalidOperationException("Invalid outfit geometry.");
            var model=new Mesh {name="VG_"+cut+(winter?"_Winter":"_Summer")};
            try
            {
                model.SetVertices(p.pos);model.SetNormals(p.normals);model.SetUVs(0,p.uv);
                model.SetTriangles(p.triangles,0);model.bindposes=p.rest.ToArray();model.boneWeights=p.weights.ToArray();
                model.RecalculateBounds();
                return model;
            }
            catch {UnityEngine.Object.Destroy(model);throw;}
        }

        private void Add(Point p, Vector3 normal, Dye dye)
        {
            pos.Add(p.Pos);weights.Add(p.Weight);normals.Add(normal);
            uv.Add(new Vector2(((int)dye+.5f)/(int)Dye.Count,.5f));
        }

        // Separate normals on adjacent panels keep the silhouette faceted. Both
        // triangles of each panel have one normal to avoid a diagonal seam.
        private void Panel(Point a,Point b,Point c,Point d,Dye dye)
        {
            Vector3 n=Vector3.Cross(c.Pos-a.Pos,d.Pos-b.Pos).normalized;
            if(n.sqrMagnitude<.5f)return;
            int first=pos.Count;
            Add(a,n,dye);Add(b,n,dye);Add(c,n,dye);Add(d,n,dye);
            triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);
            triangles.Add(first);triangles.Add(first+2);triangles.Add(first+3);
        }

        private void Band(Point[] a,Point[] b,Dye dye,bool closed=true)
        {
            int steps=closed?a.Length:a.Length-1;
            for(int i=0;i<steps;i++)
            {
                int j=(i+1)%a.Length;
                Panel(a[i],a[j],b[j],b[i],dye);
            }
        }

        private void Cap(Point[] row,Dye dye,bool top)
        {
            for(int i=1;i<row.Length-1;i++)
            {
                var a=row[0];var b=row[top?i:i+1];var c=row[top?i+1:i];
                var norm=Vector3.Cross(b.Pos-a.Pos,c.Pos-a.Pos).normalized;
                int f=pos.Count;
                Add(a,norm,dye);Add(b,norm,dye);Add(c,norm,dye);
                triangles.Add(f);triangles.Add(f+1);triangles.Add(f+2);
            }
        }

        private static Point[] Oval(Vector3 at,Vector3 across,Vector3 front,BoneWeight skin,int sides=10)
        {
            var row=new Point[sides];
            for(int i=0;i<sides;i++)
            {
                float angle=i*(2f*Mathf.PI/sides);
                row[i]=new Point(at+across*Mathf.Sin(angle)+front*Mathf.Cos(angle),skin);
            }
            return row;
        }
        private static Point[] Ring(float y,float z,float xRadius,float zRadius,BoneWeight skin,int sides=12)
            => Oval(new Vector3(0,y,z),Vector3.right*xRadius,Vector3.forward*zRadius,skin,sides);

        private static void Frame(Vector3 axis,out Vector3 across,out Vector3 front)
        {
            front=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
            across=Vector3.Cross(axis,front).normalized;
        }
    }
}
#endif
