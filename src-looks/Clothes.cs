using System;
using System.Collections.Generic;
using UnityEngine;

namespace VillageLooks
{
    // A fitted summer/winter outfit for adults. All surfaces and weights here
    // are authored from ring sections. We use only the native rig and shader.
    internal sealed class Clothes : Sculpture
    {
        private readonly Matrix4x4[] bind;
        private readonly Dictionary<string,int> joints=new Dictionary<string,int>();
        private readonly bool woman,winter,apprentice;
        private readonly int pelvis,spine,mid,chest,neck;
        private readonly float frame,shoulders,pad;
        private const int Panels=16;

        private int Bone(string name)
        {
            if(joints.TryGetValue("B_"+name,out var i))return i;
            throw new InvalidOperationException("The rig is missing "+name);
        }
        private Vector3 Point(int i)=>bind[i].inverse.MultiplyPoint3x4(Vector3.zero);
        private static BoneWeight W(int i)=>new BoneWeight{boneIndex0=i,weight0=1f};
        private static BoneWeight W(int a,int b,float f)
        {
            if(f<=0)return W(a);
            if(f>=1)return W(b);
            if(f>.5f)return new BoneWeight{boneIndex0=b,boneIndex1=a,weight0=f,weight1=1-f};
            return new BoneWeight{boneIndex0=a,boneIndex1=b,weight0=1-f,weight1=f};
        }
        private Clothes(Features f,bool female,bool cold,bool youth,Transform[] bones,Matrix4x4[] rest):base(true)
        {
            bind=rest;woman=female && !youth;winter=cold;apprentice=youth;
            for(int i=0;i<bones.Length;i++)if(bones[i]!=null)joints[bones[i].name]=i;
            pelvis=Bone("Pelvis");spine=Bone("Spine");mid=Bone("Spine1");chest=Bone("Spine2");neck=Bone("Neck");
            if(Point(pelvis).y<.8f || Point(pelvis).y>1.02f || Point(Bone("R_UpperArm")).x<.14f)
                throw new InvalidOperationException("Unrecognised skeleton");
            // Three easily recognisable silhouettes with continuous variation
            // inside each one. The two proportions segregate independently.
            frame=youth?.32f:.70f*(f.Build*.5f)+.30f*f[Trait.Frame];
            shoulders=youth?.23f:.60f*frame+.40f*f[Trait.Shoulder];
            pad=cold?.006f:0;
        }
        internal static Mesh Create(Features f,bool woman,bool winter,bool youth,Transform[] joints,Matrix4x4[] rest)
        {
            var loom=new Clothes(f,woman,winter,youth,joints,rest);
            loom.Tailor();
            loom.Arm(false);loom.Arm(true);
            loom.Leg(false);loom.Leg(true);
            return loom.Finish("VL_"+(youth?"Apprentice":woman?"Gown":"Tunic")+"_"+f.Build+(winter?"_Winter":"_Summer"),rest);
        }

        // At the hem, both legs share the front and back folds. A four-way
        // weighting prevents the centre panel from following just one foot.
        private static BoneWeight Folds(int low,int high,int farLow,int farHigh,float highPart,float across)
        {
            if(across<=.001f)return W(low,high,highPart);
            bool rise=highPart>.5f;
            float a=rise?highPart:1-highPart,b=1-a;
            bool flip=a*across<b*(1-across);
            int next=rise?farHigh:farLow,third=rise?low:high;
            return new BoneWeight {
                boneIndex0=rise?high:low,boneIndex1=flip?third:next,
                boneIndex2=flip?next:third,boneIndex3=rise?farLow:farHigh,
                weight0=a*(1-across),weight1=flip?b*(1-across):a*across,
                weight2=flip?a*across:b*(1-across),weight3=b*across
            };
        }
        private void Tailor()
        {
            int rt=Bone("R_Thigh"),lt=Bone("L_Thigh"),rc=Bone("R_Calf"),lc=Bone("L_Calf");
            float hip=Point(pelvis).y,waist=Point(spine).y,high=Point(Bone("R_UpperArm")).y;
            var top=Point(neck);
            V[] Ring(float y,float rx,float front,float back,BoneWeight w,float pleat=0f,float dip=0f)
            {
                var row=new V[Panels];
                for(int i=0;i<Panels;i++)
                {
                    float a=2f*Mathf.PI*i/Panels,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float ridge=pleat*((i&1)==0?.33f:-.68f);
                    float fall=hip-y,z=c*((c>0?front:back)+ridge);
                    var skin=w;
                    if(fall>.0001f)
                    {
                        bool right=s>=0;
                        int near=right?rt:lt,far=right?lt:rt;
                        float t=Mathf.Clamp01(1f-Mathf.Abs(s)*1.44f)*.5f;
                        if(fall<.18f)
                        {
                            float f=fall/.18f;
                            float x=f*(1-t),other=f*t,k=1-f;
                            if(k>=x)skin=new BoneWeight{boneIndex0=pelvis,weight0=k,boneIndex1=near,weight1=x,boneIndex2=far,weight2=other};
                            else if(k>=other)skin=new BoneWeight{boneIndex0=near,weight0=x,boneIndex1=pelvis,weight1=k,boneIndex2=far,weight2=other};
                            else skin=new BoneWeight{boneIndex0=near,weight0=x,boneIndex1=far,weight1=other,boneIndex2=pelvis,weight2=k};
                        }
                        else skin=Folds(near,right?rc:lc,far,right?lc:rc,Mathf.SmoothStep(0,.94f,Mathf.InverseLerp(.33f,.73f,fall)),t);
                    }
                    row[i]=new V(new Vector3((rx+ridge)*s,y-dip*Mathf.Pow(Mathf.Max(0,c),3f),z),skin);
                }
                return row;
            }
            void Stripe(V[] bottom,V[] upperRow,Ink tint)
            {
                for(int i=0;i<Panels;i++)
                {
                    int j=(i+1)%Panels,band=Math.Min(i,Panels-i-1);
                    Face(bottom[i],bottom[j],upperRow[j],upperRow[i],band==3 || band==4?Ink.Side:tint);
                }
            }
            float hips=(woman?.145f:.139f)+frame*(woman?.059f:.040f)+pad;
            float flank=(woman?.101f:.123f)+frame*(woman?.045f:.028f)+pad;
            float depth=(woman?.081f:.094f)+frame*.028f+pad;
            float upperWidth=(woman?.142f:.152f)+shoulders*(woman?.040f:.069f)+pad;
            float ease=frame*.027f+pad;
            float hem=woman?.164f:hip-(apprentice?.24f:.212f);
            float hemWidth=woman?.223f+.04f*frame+pad:hips+.040f;
            float hemDepth=woman?.174f+ease:.135f+ease;
            float fold=woman?.015f:.003f;
            var baseRow=Ring(hem,hemWidth,hemDepth,hemDepth+.012f,W(pelvis),fold);
            var border=Ring(hem+.027f,hemWidth-.002f,hemDepth-.002f,hemDepth+.010f,W(pelvis),fold);
            var thread=Ring(hem+.036f,hemWidth-.003f,hemDepth-.003f,hemDepth+.009f,W(pelvis),fold);
            var middle=Ring(woman?hip-.341f:hip-.129f,(hips+hemWidth)*.50f+.004f,
                (woman?.146f:.124f)+ease,(woman?.159f:.129f)+ease,W(pelvis),fold*.85f);
            var seat=Ring(hip-.056f,hips+.009f,.112f+ease,.125f+ease,W(pelvis),fold*.36f);
            var hipRow=Ring(hip+.011f,hips,.106f+ease,.119f+ease,W(pelvis,spine,.19f));
            var belt=W(spine,mid,.39f);
            float seam=waist+(woman?.052f:.016f);
            var waistLow=Ring(seam-.016f,flank+.006f,depth+.009f,depth+.004f,belt);
            var waistHigh=Ring(seam+.014f,flank+.004f,depth+.008f,depth+.003f,belt);
            var ribs=Ring(Point(mid).y+.035f,flank+.015f,depth+.010f,depth+.010f,W(mid,chest,.17f));
            // Stagger the front of the chest panels with the opening. The
            // outer collar must not fold back through the front of the tunic.
            float drop=woman?.087f:.114f;
            var breast=Ring(Point(chest).y-.035f,upperWidth,(woman?.111f:.108f)+ease,.120f+ease,W(mid,chest,.82f),0,.037f);
            var upper=Ring(high-.043f,upperWidth+.026f,.101f+ease,.114f+ease,W(chest),0,.065f);
            var sleeve=Ring(high+.026f,upperWidth+.014f,.085f+ease,.111f+ease,W(chest),0,drop-.009f);
            var neckLine=Ring(high+.068f,woman?.117f:.105f,.088f+ease,.112f,W(chest,neck,.09f),0,drop);
            var braid=Ring(high+.072f,woman?.101f:.091f,.079f+ease,.1f,W(chest,neck,.10f),0,drop-.012f);
            var shirt=Ring(high+.076f,.072f,.043f,.095f,W(chest,neck,.13f),0,.025f);
            var neckBase=Ring(high+.077f,woman?.052f:.062f,.027f,.091f,W(chest,neck,.25f),0,.018f);
            float thick=woman?.054f+frame*.006f:.060f+frame*.011f;
            var neckEnd=Ring(top.y+.018f,thick,thick+top.z,thick-top.z,W(neck));
            Lid(baseRow,Ink.Sole,false);
            Sew(baseRow,border,Ink.Border);Sew(border,thread,Ink.Thread);
            Stripe(thread,middle,Ink.Fabric);Stripe(middle,seat,Ink.Fabric);Stripe(seat,hipRow,Ink.Fabric);
            Stripe(hipRow,waistLow,Ink.Fabric);Sew(waistLow,waistHigh,Ink.Boot);
            Stripe(waistHigh,ribs,Ink.Fabric);Stripe(ribs,breast,Ink.Fabric);
            Stripe(breast,upper,Ink.Fabric);Sew(upper,sleeve,Ink.Fabric);Sew(sleeve,neckLine,Ink.Fabric);
            Sew(neckLine,braid,winter?Ink.Border:Ink.Thread);Sew(braid,shirt,Ink.Shirt);
            Sew(shirt,neckBase,Ink.Linen);Sew(neckBase,neckEnd,Ink.Skin);Lid(neckEnd,Ink.Skin,true);
            Pin(0,seam,depth+.012f,woman?.020f:.025f,belt);
            Pin(0,high+.069f-drop,.092f+ease,.013f,W(chest,neck,.09f));
        }
        private void Pin(float cx,float y,float z,float radius,BoneWeight w)
        {
            V P(float x,float h,float d)=>new V(new Vector3(cx+x*radius,y+h*radius,z+d*radius),w);
            Face(P(0,-1,0),P(1,0,0),P(0,1,0),P(-1,0,0),Ink.Bronze);
            Face(P(0,-.52f,.08f),P(.52f,0,.08f),P(0,.52f,.08f),P(-.52f,0,.08f),Ink.Border);
        }
        private static V[] RingAt(Vector3 center,Vector3 x,Vector3 front,BoneWeight w)
        {
            var ring=new V[8];
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI/4f;
                ring[i]=new V(center+x*Mathf.Sin(a)+front*Mathf.Cos(a),w);
            }
            return ring;
        }
        private void Arm(bool right)
        {
            string tag=right?"R_":"L_";
            int upper=Bone(tag+"UpperArm"),lower=Bone(tag+"Forearm"),hand=Bone(tag+"Hand");
            var a=Point(upper);var b=Point(lower);var c=Point(hand);
            var axis=(c-a).normalized;
            var z=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
            var x=Vector3.Cross(axis,z).normalized;
            V[] Row(Vector3 centre,float w,float d,BoneWeight weight) => RingAt(centre,x*w,z*d,weight);
            float size=woman?.048f+frame*.017f:.048f+shoulders*.042f;
            float wrist=woman?.027f+frame*.006f:.029f+frame*.011f;
            float flex=woman?.040f+frame*.012f:.041f+frame*.023f;
            float cuff=winter?.009f:0;
            var inward=Vector3.right*(right?-.043f:.043f);
            var start=Row(a+inward+Vector3.up*.012f,.038f,.050f,W(chest));
            var round=Row(a+inward*.32f+axis*.003f,size+.004f+pad,size+.006f+pad,W(chest,upper,.55f));
            var cap=Row(a+axis*.064f,size+.011f+pad,size+.009f+pad,W(upper));
            var end=Row(a+axis*.114f,size+.004f+pad,size+.009f+pad,W(upper));
            var hem=Row(a+axis*.137f,size+.002f+pad,size+.006f+pad,W(upper));
            var muscle=Row(a+axis*.164f,size+pad,size+.001f+pad,W(upper));
            var elbow=Row(b,flex*.86f+cuff,flex*.94f+cuff,W(upper,lower,.45f));
            var arm=Row(b+axis*.063f,flex+cuff,flex+.002f+cuff,W(lower));
            var band=Row(c-axis*.054f,wrist+.008f+cuff,wrist+.011f+cuff,W(lower));
            var sleeve=Row(c-axis*.006f,wrist+cuff,wrist+.002f+cuff,W(lower,hand,.15f));
            Lid(start,Ink.Fabric,false);Sew(start,round,Ink.Fabric);Sew(round,cap,Ink.Fabric);
            Sew(cap,end,Ink.Fabric);Sew(end,hem,Ink.Border);
            var under=woman || winter || apprentice?Ink.Shirt:Ink.Skin;
            Sew(hem,muscle,under);Sew(muscle,elbow,under);
            Sew(elbow,arm,woman?Ink.Linen:under);Sew(arm,band,winter || apprentice?Ink.Shirt:Ink.Skin);
            Sew(band,sleeve,winter || apprentice?Ink.Cuff:Ink.Skin);Lid(sleeve,Ink.Skin,true);
            float p=woman?.026f:.031f;
            var root=Row(c-axis*.015f,p,p+.005f,W(hand));
            var palm=Row(c+axis*.053f,p-.003f,p+.012f,W(hand));
            var tip=Row(c+axis*.115f,p-.005f,p+.010f,W(hand));
            var edge=Row(c+axis*.138f,p-.011f,p+.001f,W(hand));
            Lid(root,Ink.Skin,false);Sew(root,palm,Ink.Skin);Sew(palm,tip,Ink.Skin);
            Sew(tip,edge,Ink.Skin);Lid(edge,Ink.Skin,true);
            var thumb=Row(c+axis*.034f+z*.032f,.015f,.017f,W(hand));
            var nail=Row(c+axis*.080f+z*.048f,.011f,.013f,W(hand));
            Lid(thumb,Ink.Skin,false);Sew(thumb,nail,Ink.Skin);Lid(nail,Ink.Skin,true);
        }
        private void Leg(bool right)
        {
            string side=right?"R_":"L_";
            int thigh=Bone(side+"Thigh"),calf=Bone(side+"Calf"),foot=Bone(side+"Foot");
            var a=Point(thigh);var b=Point(calf);var c=Point(foot);
            V[] Row(Vector3 p,float w,float d,BoneWeight weight)=>RingAt(p,Vector3.right*w,Vector3.forward*d,weight);
            float bulk=woman?.002f:frame*.017f;
            if(!woman)
            {
                var top=Row(Vector3.Lerp(a,b,.25f),.072f+bulk,.080f+bulk,W(thigh));
                var fold=Row(Vector3.Lerp(a,b,.86f),.059f+bulk,.069f+bulk,W(thigh));
                var knee=Row(b,.050f+bulk,.058f+bulk,W(thigh,calf,.57f));
                var shin=Row(Vector3.Lerp(b,c,.33f),.052f+bulk,.063f+bulk,W(calf));
                var ankle=Row(Vector3.Lerp(b,c,.86f),.040f+bulk,.049f+bulk,W(calf));
                Lid(top,Ink.Trouser,true);
                Sew(fold,top,Ink.Trouser);Sew(knee,fold,Ink.Trouser);Sew(shin,knee,Ink.Trouser);Sew(ankle,shin,Ink.Trouser);
            }
            var tube=Vector3.Lerp(c,b,woman?.55f:winter?.71f:.58f);
            var turn=Row(tube,.064f+bulk,.070f+bulk,W(calf));
            var cuff=Row(tube-Vector3.up*.039f,.067f+bulk,.076f+bulk,W(calf));
            var heel=Row(c+Vector3.up*.038f,.050f+bulk,.067f,W(calf,foot,.54f));
            Lid(turn,Ink.Boot,true);Sew(cuff,turn,Ink.Cuff);Sew(heel,cuff,Ink.Boot);
            var toe=c+Vector3.forward*.071f;
            var sole=Row(new Vector3(toe.x,.006f,toe.z),.067f,.138f,W(foot));
            var sideRow=Row(new Vector3(toe.x,.029f,toe.z),.066f,.137f,W(foot));
            var topRow=Row(new Vector3(toe.x,.077f,toe.z-.009f),.061f,.125f,W(foot));
            Lid(sole,Ink.Sole,false);Sew(sole,sideRow,Ink.Sole);Sew(sideRow,topRow,Ink.Boot);Sew(topRow,heel,Ink.Boot);
        }
    }
}
