using UnityEngine;

namespace VillageLooks
{
    internal sealed partial class Portrait
    {
        // Match the native style identifier. Never replace an unrecognised
        // third-party haircut, fill a bald scalp or change the saved style.
        internal static bool Fits(string name)
        {
            switch(name)
            {
                case "hair_long":case "hair_braids":case "hair_shoulders":case "hair_tail":case "hair_short":
                case "hair_afro_A":case "hair_afro_B":case "hair_afro_C":case "hair_afro_D":
                case "Male_Hair_Long":case "Male_Hair_Fratar":case "Male_Hair_Stripe":case "Male_Hair_Medium":
                case "Male_Hair_Bald":
                case "Male_Hair_Afro_A":case "Male_Hair_Afro_B":case "Male_Hair_Afro_C":case "Male_Hair_Afro_D":
                    return true;
                default:return false;
            }
        }

        private void Hair(string key)
        {
            bool curl=key.Contains("afro_") || key.Contains("Afro_");
            bool crop=key=="hair_short" || key=="Male_Hair_Fratar";
            bool plait=key=="hair_braids";
            bool loose=key=="hair_shoulders" || key=="hair_long" || key=="Male_Hair_Long";
            bool tail=key=="hair_tail",knot=key=="Male_Hair_Stripe" || key=="hair_afro_B";
            float thick=curl?.009f:crop?-.003f:0;
            float radius=Mathf.Max(.099f,rows[5][5].p.x+.009f)+thick;
            float fall=softness*.041f;
            int part=(f.Seed&1)==0?1:-1;
            var shell=new V[6][];
            for(int j=0;j<shell.Length;j++)shell[j]=new V[Sides];
            for(int i=0;i<Sides;i++)
            {
                float a=i*2*Mathf.PI/Sides,x=Mathf.Sin(a),z=Mathf.Cos(a);
                float ripple=(i%2==0?1:-1)*.0017f;
                float front=Mathf.Clamp01(z),back=Mathf.Clamp01(-z);
                float line=-.016f+.081f*Mathf.SmoothStep(0f,1f,Mathf.Clamp01(front*1.35f))-.077f*back;
                line-=.012f*front*(1-Mathf.Abs(x));
                if(!female)line+=.010f*front;
                if(crop)line+=.006f;
                float depth=z>0?.114f:.109f;
                V P(float y,float scale,float shift)=>new V(new Vector3(x*(radius*scale+ripple),y,.042f+shift+z*((depth+thick)*scale+ripple)));
                shell[0][i]=P(line,.81f,-.006f);
                shell[1][i]=P(line+.001f,1.00f,0f);
                shell[2][i]=P(.059f+.016f*front-.044f*back,1.017f,-.002f);
                shell[3][i]=P(.095f+.007f*front+thick,.88f,-.009f);
                shell[4][i]=P(.124f+thick,.58f,-.011f);
                shell[5][i]=P(.136f+thick,.22f,-.010f);
            }
            Sew(shell[0],shell[1],Ink.Root);
            for(int band=1;band<shell.Length-1;band++)
                for(int i=0;i<Sides;i++)
                {
                    int j=(i+1)%Sides;
                    var ink=i%5==1?Ink.Wave:i%7==3?Ink.Glint:Ink.Hair;
                    Face(shell[band][i],shell[band][j],shell[band+1][j],shell[band+1][i],ink);
                }
            Lid(shell[5],Ink.Hair,true);
            if(curl)
            {
                bool full=key.EndsWith("_C") || key.EndsWith("_A");
                for(int j=0;j<(full?10:8);j++)
                {
                    float angle=j*2f*Mathf.PI/(full?10:8);
                    float wave=j%2==0?.002f:-.003f;
                    float y=.043f+Mathf.Cos(angle)*.051f+wave;
                    Coil(new Vector3(.085f*Mathf.Sin(angle),y,.041f+.087f*Mathf.Cos(angle)),
                        full?.049f:.040f,(full?.058f:.045f)+wave,full?.045f:.039f,j%3==0?Ink.Wave:Ink.Hair);
                }
                if(full)Coil(new Vector3(0,.122f,.026f),.088f,.047f,.086f,Ink.Hair);
                if(key.EndsWith("_D"))
                    foreach(int s in new[]{-1,1})Coil(new Vector3(s*.056f,.083f,-.053f),.063f,.071f,.070f,Ink.Wave);
            }
            else
            {
                foreach(int s in new[]{-1,1})
                {
                    bool far=s==part;
                    float drop=far && !knot?.009f:0;
                    float side=.09f*s;
                    Strand(new[]{
                        new Vector3(-part*.020f,.089f,.072f),
                        new Vector3(-part*.023f,far?.082f:.067f,far?.121f:.124f),
                        new Vector3(s*.049f,.070f-drop,.137f),
                        new Vector3(s*.078f,.052f-drop,.123f),
                        new Vector3(side,.027f,.087f),
                        new Vector3(side,-.023f,.069f)},
                        new[]{.006f,.014f,far?.021f:.013f,.017f,.013f,crop?.001f:.005f},1.04f,far?Ink.Hair:Ink.Wave);
                    if(!crop && !knot && !tail)
                    {
                        Strand(new[]{new Vector3(.057f*s,.102f,.081f),new Vector3(.093f*s,.069f,.073f),
                            new Vector3(.101f*s,.035f,.055f),new Vector3(.102f*s,-.013f,.058f),
                            new Vector3(.094f*s,loose?-.083f:-.049f,.073f)},
                            new[]{.011f,.021f,.020f,.010f,.002f},1.14f,Ink.Glint);
                    }
                }
            }
            if(knot || tail)
            {
                var tie=new Vector3(0,tail?.031f:.106f,tail?-.064f:-.021f);
                Coil(tie,.039f,.028f,.039f,Ink.Thread);
                if(knot)Coil(tie+new Vector3(0,.036f,-.008f),.059f,.047f,.051f,Ink.Hair);
                else Strand(new[]{tie,new Vector3(0,.055f,-.100f),new Vector3(.012f,-.016f,-.130f),
                        new Vector3(.029f,-.115f,-.128f),new Vector3(.017f,-.252f+fall,-.111f)},
                        new[]{.024f,.047f,.050f,.037f,.006f},.84f,Ink.Wave);
            }
            if(loose || plait)
            {
                float length=key=="hair_long"?.323f:plait?.197f:.174f;
                for(int i=-3;i<=3;i++)
                {
                    float a=i*.485f,x=Mathf.Sin(a),z=Mathf.Cos(a);
                    float d=length-.050f*x*x-fall;
                    var path=new[]{new Vector3(.084f*x,.052f,.025f-.082f*z),
                        new Vector3(.097f*x,-.018f,.018f-.088f*z),
                        new Vector3(.100f*x,-.077f,.015f-.100f*z),
                        new Vector3(.100f*x,-d*.76f,-.029f-.084f*z),
                        new Vector3(.109f*x,-d,-.045f-.069f*z)};
                    Strand(path,new[]{.025f,.032f,.033f,.030f,.012f},1.11f,i%2==0?Ink.Hair:Ink.Wave);
                }
                foreach(int s in new[]{-1,1})
                {
                    if(plait)
                    {
                        for(int j=0;j<6;j++)
                        {
                            float t=j/5f;
                            float x=s*(.096f+.014f*Mathf.Sin(t*Mathf.PI)+(j%2==0?.004f:-.004f));
                            Coil(new Vector3(x,-.027f-t*(.191f-fall),.054f+.065f*t),
                                .024f-t*.007f,.028f-t*.006f,.022f-t*.004f,j%2==0?Ink.Wave:Ink.Hair);
                        }
                        Coil(new Vector3(.096f*s,-.233f+fall,.120f),.016f,.012f,.018f,Ink.Bronze);
                    }
                    else if(female)
                    {
                        Strand(new[]{new Vector3(.091f*s,.027f,.049f),new Vector3(.098f*s,-.021f,.059f),
                            new Vector3(.097f*s,-.089f,.072f),new Vector3(.103f*s,-.134f+fall*.6f,.103f),
                            new Vector3(.087f*s,-.186f+fall,.100f)},
                            new[]{.009f,.017f,.014f,.011f,.001f},1.32f,s==part?Ink.Hair:Ink.Wave);
                    }
                }
            }
        }

        private void Coil(Vector3 p,float x,float y,float z,Ink color)
        {
            V[] Ring(float offset,float radius)
            {
                var row=new V[6];
                for(int i=0;i<row.Length;i++)
                {
                    float t=(i+offset*.4f)*Mathf.PI/3;
                    row[i]=new V(p+new Vector3(Mathf.Sin(t)*x*radius,y*offset,Mathf.Cos(t)*z*radius));
                }
                return row;
            }
            var bottom=Ring(-.88f,.59f);var mid=Ring(0f,1f);var top=Ring(.88f,.57f);
            Lid(bottom,color,false);Sew(bottom,mid,color);Sew(mid,top,color);Lid(top,color,true);
        }

        // Parallel transport keeps a long lock from twisting as it curves
        // down from the crown. Each plait or lock shares the portrait draw.
        private void Strand(Vector3[] path,float[] widths,float depth,Ink color)
        {
            var normal=Vector3.forward;
            V[] last=null;
            for(int i=0;i<path.Length;i++)
            {
                Vector3 axis=(path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)]).normalized;
                normal=Vector3.ProjectOnPlane(normal,axis).normalized;
                if(normal.sqrMagnitude<.9f)normal=Vector3.ProjectOnPlane(Vector3.up,axis).normalized;
                var across=Vector3.Cross(axis,normal).normalized;
                var row=new V[6];
                for(int j=0;j<row.Length;j++)
                {
                    float a=j*Mathf.PI/3;
                    row[j]=new V(path[i]+widths[i]*(Mathf.Sin(a)*across+Mathf.Cos(a)*normal*depth));
                }
                if(last==null)Lid(row,color,false);
                else Sew(last,row,color);
                last=row;
            }
            Lid(last,color,true);
        }
    }
}
