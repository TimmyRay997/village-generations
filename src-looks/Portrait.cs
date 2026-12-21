using System;
using UnityEngine;

namespace VillageLooks
{
    // A single rigid mesh under the native neck. All coordinates here are our own design.
    internal sealed partial class Portrait : Sculpture
    {
        private readonly Features f;
        private readonly bool female,young;
        private readonly float softness;
        private const int Sides=20;
        private readonly V[][] rows=new V[13][];
        private Portrait(Features features,bool woman,int years):base(false)
        {
            f=features;female=woman;young=years<16;
            softness=Mathf.Clamp01((16f-years)/15f);
        }

        internal static Mesh Create(Features f,bool female,int years,string haircut,string beard,string moustache,bool painted)
        {
            var face=new Portrait(f,female,years);
            bool receding=haircut=="Male_Hair_Bald";
            face.Form(receding,painted);
            if(!receding && !String.IsNullOrEmpty(haircut))face.Hair(haircut);
            if(!female && years>=15)face.FacialHair(beard,moustache);
            return face.Finish(painted?"VL_FacePainted":"VL_Face");
        }

        private V[] Level(float y,float rx,float front,float back,float fullness)
        {
            var set=new V[Sides];
            for(int i=0;i<Sides;i++)
            {
                float angle=i*2f*Mathf.PI/Sides,x=Mathf.Sin(angle),z=Mathf.Cos(angle);
                float mid=.042f;
                float depth=z>=0?mid+(front-mid)*Mathf.Pow(z,fullness):mid+(mid-back)*z;
                set[i]=new V(new Vector3(rx*x,y,depth));
            }
            return set;
        }

        private void Form(bool receding,bool painted)
        {
            float jaw=f[Trait.Jaw],breadth=f[Trait.Width],cheek=f[Trait.Cheek];
            float wide=(female?.087f:.093f)+.015f*(breadth-.5f)+.003f*softness;
            float baseJaw=(female?.065f:.075f)+.016f*(jaw-.5f)+.006f*softness;
            float under=(female?.034f:.041f)+.014f*jaw+.005f*softness;
            float chin=-.108f+.014f*softness-(female?0f:.005f);
            rows[0]=Level(chin,under*.72f,.125f,.068f,.86f);
            rows[1]=Level(chin+.011f,under+.006f,.139f,.033f,.76f);
            rows[2]=Level(-.078f+softness*.007f,baseJaw,.143f,-.005f,.76f);
            rows[3]=Level(-.054f,Mathf.Lerp(baseJaw,wide,.67f),.145f,-.028f,.71f);
            rows[4]=Level(-.035f,wide+.007f*(cheek-.5f),.143f,-.046f,.74f);
            rows[5]=Level(-.017f,wide,.143f,-.051f,.77f);
            rows[6]=Level(.003f,wide-.002f,.142f,-.055f,.72f);
            rows[7]=Level(.021f,wide,.147f,-.055f,.70f);
            rows[8]=Level(.045f,.091f,.147f,-.053f,.84f);
            rows[9]=Level(.070f,.086f,.140f,-.048f,.94f);
            rows[10]=Level(.090f,.074f,.127f,-.036f,1f);
            rows[11]=Level(.105f,.052f,.102f,-.014f,1f);
            rows[12]=Level(.111f,.024f,.078f,.010f,1f);
            if(!painted)
            {
                // One uninterrupted skin surface, with a shallow ridge inside
                // its existing planes. No eye decals, sockets, lips or eyeliner.
                float brow=f[Trait.Brow]-.5f,temple=f[Trait.Eye]-.5f;
                float bridge=(female?.0055f:.009f)+f[Trait.Nose]*.007f-softness*.003f;
                for(int j=0;j<Sides;j++)
                {
                    float front=Mathf.Max(0,Mathf.Cos(j*2f*Mathf.PI/Sides));
                    rows[7][j].p.y+=.008f*front*brow;
                    rows[6][j].p.x*=1f+.063f*temple;
                    rows[2][j].p.x*=1f+.068f*(f[Trait.Mouth]-.5f);
                }
                rows[3][0].p.z+=bridge*.16f;
                rows[4][0].p.z+=bridge;
                rows[5][0].p.z+=bridge*.50f;
                rows[6][0].p.z+=bridge*.18f;
            }
            Lid(rows[0],Ink.Jaw,false);
            for(int i=0;i<rows.Length-1;i++)
            {
                for(int j=0;j<Sides;j++)
                {
                    int next=(j+1)%Sides,col=Math.Min(j,Sides-1-j);
                    var ink=i==0 || (i<3 && col>2)?Ink.Jaw:
                        painted && col==1 && i==4?Ink.Cheek:Ink.Skin;
                    if(receding && (col>=6 && i>=3 && i<=8 || col>=5 && i>=5 && i<=8 ||
                        col==4 && i>=6 && i<=7))ink=i==8?Ink.Glint:Ink.Wave;
                    int first=pos.Count;
                    Face(rows[i][j],rows[i][next],rows[i+1][next],rows[i+1][j],ink);
                    for(int k=first;k<pos.Count;k++)
                    {
                        var v=pos[k];
                        var n=new Vector3(v.x*1.17f,v.y*.72f,v.z-.04f).normalized;
                        smooth[k]=Vector3.Lerp(smooth[k],n,.38f).normalized;
                    }
                }
            }
            Lid(rows[12],Ink.Skin,true);
            Ear(-1,wide);Ear(1,wide);
            if(painted){Eye(-1,wide);Eye(1,wide);Nose();Mouth();}
        }

        // Project features onto the hand-authored cheek planes. The small
        // offsets are real layers; they don't depend on the camera angle.
        private V On(float x,float y,float inset)
        {
            float z=.140f;
            for(int k=1;k<rows.Length;k++)
            {
                if(y>rows[k][0].p.y)continue;
                float t=Mathf.InverseLerp(rows[k-1][0].p.y,rows[k][0].p.y,y);
                float At(V[] set)
                {
                    for(int i=1;i<=Sides/4;i++)
                    {
                        var u=set[i-1].p;var v=set[i].p;
                        if(Math.Abs(x)>v.x)continue;
                        return Mathf.Lerp(u.z,v.z,Mathf.InverseLerp(u.x,v.x,Math.Abs(x)));
                    }
                    return set[Sides/4].p.z;
                }
                z=Mathf.Lerp(At(rows[k-1]),At(rows[k]),t);
                break;
            }
            return new V(new Vector3(x,y,z+inset));
        }

        private void Ear(int sign,float width)
        {
            float x=sign*(width-.003f);
            V Point(float dx,float y,float z)=>new V(new Vector3(x+sign*dx,y,z));
            var a=Point(-.006f,-.044f,.058f);var b=Point(.012f,-.035f,.043f);
            var c=Point(.016f,.007f,.037f);var d=Point(-.005f,.015f,.057f);
            var centre=Point(.010f,-.013f,.064f);
            void Tri(V p,V q,Ink ink)
            {
                if(sign>0)Triangle(p,q,centre,ink);else Triangle(q,p,centre,ink);
            }
            Tri(a,b,Ink.Skin);Tri(b,c,Ink.Ear);Tri(c,d,Ink.Skin);Tri(d,a,Ink.Ear);
        }

        private void Eye(int side,float width)
        {
            float shape=f[Trait.Eye],brow=f[Trait.Brow];
            float x=side*width*(.404f+.043f*(shape-.5f));
            float y=-.012f-softness*.0035f+.002f*(shape-.5f);
            float length=(female?.018f:.0168f)+.0034f*shape+.0020f*softness;
            float slope=(shape-.40f)*.0035f+.0013f*softness;
            float height=(female?.0088f:.0078f)+.0017f*shape+.0036f*softness;
            V E(float u,float v,float z)=>On(x+side*length*u,y+v*height+u*slope,z);
            void Patch(V a,V b,V c,V d,Ink paint)
            {
                if(side>0)Face(a,b,c,d,paint);else Face(b,a,d,c,paint);
            }
            void Tri(V a,V b,V c,Ink paint)
            {
                if(side>0)Triangle(a,b,c,paint);else Triangle(a,c,b,paint);
            }
            // Small almond-shaped sockets. Build the lids in short panels so
            // that they follow the face even on a broad or a young cheek.
            const float white=.0018f,iris=.0032f,pupil=.0042f,edge=.0052f;
            Tri(E(-1,-.03f,white),E(-.43f,-.65f,white),E(-.43f,.57f,white),Ink.White);
            Patch(E(-.43f,-.65f,white),E(.43f,-.65f,white),E(.43f,.60f,white),E(-.43f,.57f,white),Ink.White);
            Tri(E(.43f,-.65f,white),E(1,.03f,white),E(.43f,.60f,white),Ink.White);
            Patch(E(-.46f,-.23f,iris),E(-.24f,-.72f,iris),E(.22f,-.72f,iris),E(.43f,-.23f,iris),Ink.Iris);
            Patch(E(-.46f,-.23f,iris),E(.43f,-.23f,iris),E(.40f,.69f,iris),E(-.43f,.68f,iris),Ink.Iris);
            Patch(E(-.23f,-.38f,pupil),E(.19f,-.38f,pupil),E(.19f,.56f,pupil),E(-.23f,.56f,pupil),Ink.Pupil);
            float light=side>0?-.19f:.12f;
            Patch(E(light-.078f,.09f,edge),E(light+.078f,.09f,edge),E(light+.078f,.39f,edge),E(light-.078f,.39f,edge),Ink.Spark);
            Patch(E(-1,-.08f,edge),E(-.43f,.49f,edge),E(-.47f,.79f,edge),E(-1,.03f,edge),Ink.Lash);
            Patch(E(-.43f,.49f,edge),E(.02f,.63f,edge),E(.02f,.98f,edge),E(-.47f,.79f,edge),Ink.Lash);
            Patch(E(.02f,.63f,edge),E(.43f,.52f,edge),E(.54f,.89f,edge),E(.02f,.98f,edge),Ink.Lash);
            Patch(E(.43f,.52f,edge),E(1,.01f,edge),E(female && !young?1.18f:1.04f,.27f,edge),E(.54f,.89f,edge),Ink.Lash);
            float rise=(female?.023f:.021f)+.0045f*(brow-.5f)+.001f*softness;
            float thick=(female?.0047f:.0066f)+brow*.0026f-.001f*softness;
            float arch=.0020f+.004f*brow;
            V B(float u,float dy)=>On(x+side*length*u,y+rise+dy,.0034f);
            Patch(B(-1,-.0009f),B(.03f,arch*.62f),B(.03f,thick+arch*.67f),B(-.94f,thick*.63f),Ink.Brow);
            Patch(B(.03f,arch*.62f),B(.52f,arch),B(.55f,thick*.76f+arch),B(.03f,thick+arch*.67f),Ink.Brow);
            Tri(B(.52f,arch),B(1.34f,-.0017f),B(.55f,thick*.76f+arch),Ink.Brow);
        }

        private void Nose()
        {
            float nose=f[Trait.Nose];
            float tip=-.043f+.0055f*softness+(nose-.5f)*.009f;
            float radius=.010f+.005f*nose-.0020f*softness;
            float depth=(female?.014f:.0185f)+.0075f*nose-.006f*softness;
            float half=radius*.40f;
            var l=On(-radius,tip-.003f,.001f);var r=On(radius,tip-.003f,.001f);
            var a=On(-half,tip,depth);var b=On(half,tip,depth);
            var u=On(-.004f,.003f,.0009f);var v=On(.004f,.003f,.0009f);
            var m=On(-half,tip*.67f,depth*.53f);var n=On(half,tip*.67f,depth*.53f);
            var ls=On(-radius*.71f,tip*.67f,.0009f);var rs=On(radius*.71f,tip*.67f,.0009f);
            var bottom=On(0,tip-.0075f,.003f);
            Triangle(ls,m,u,Ink.Skin);Face(m,n,v,u,Ink.Skin);Triangle(n,rs,v,Ink.Skin);
            Face(l,a,m,ls,Ink.Skin);Face(a,b,n,m,Ink.Light);Face(b,r,rs,n,Ink.Skin);
            Triangle(l,bottom,a,Ink.Jaw);Triangle(a,bottom,b,Ink.Jaw);Triangle(bottom,r,b,Ink.Jaw);
        }

        private void Mouth()
        {
            float width=.019f+.009f*f[Trait.Mouth]-.0025f*softness;
            float y=-.070f+.007f*softness;
            var l=On(-width,y+.0025f,.0024f);var r=On(width,y+.0025f,.0024f);
            Face(l,On(-width*.45f,y-.005f,.0032f),On(width*.45f,y-.005f,.0032f),r,Ink.Lip);
            Face(l,r,On(width*.32f,y+.0052f,.0031f),On(-width*.32f,y+.0052f,.0031f),Ink.Lip);
            Face(l,On(-width*.4f,y-.0008f,.0044f),On(-width*.4f,y+.0016f,.0044f),On(-width*.98f,y+.0034f,.0044f),Ink.Mouth);
            Face(On(-width*.4f,y-.0008f,.0044f),On(width*.4f,y-.0008f,.0044f),On(width*.4f,y+.0016f,.0044f),On(-width*.4f,y+.0016f,.0044f),Ink.Mouth);
            Face(On(width*.4f,y-.0008f,.0044f),r,On(width*.98f,y+.0034f,.0044f),On(width*.4f,y+.0016f,.0044f),Ink.Mouth);
        }
    }
}
