using UnityEngine;

namespace VillageLooks
{
    internal sealed partial class Portrait
    {
        internal static bool FitsBeard(string key)
        {
            switch(key)
            {
                case "Male_Beard_Braid": case "Male_Beard_Clasic": case "Male_Beard_Goate":
                case "Male_Beard_Long": case "Male_Beard_Mutton":return true;
                default:return false;
            }
        }
        internal static bool FitsStache(string key)
        {
            switch(key)
            {
                case "Male_Moustache_Long": case "Male_Moustache_Mutton": case "Male_Moustache_Short":
                case "Male_Moustache_Thick": case "Male_Moustache_Thin":return true;
                default:return false;
            }
        }

        // Follow the cheek sections rather than hanging a rigid accessory
        // in front of the mouth. The braid is tied just below the chin.
        private void FacialHair(string beard,string moustache)
        {
            if(beard!=null)
            {
                bool sides=beard=="Male_Beard_Mutton",goatee=beard=="Male_Beard_Goate";
                bool longBeard=beard=="Male_Beard_Long",braid=beard=="Male_Beard_Braid";
                float length=longBeard?.083f:braid?.033f:sides?.001f:goatee?.015f:.009f;
                var line=new[]{-.083f,-.076f,-.059f,-.049f,-.026f,.014f,.013f};
                var low=new[]{-.117f,-.116f,-.109f,-.096f,-.077f,-.052f,-.026f};
                int first=goatee?0:sides?2:0,last=goatee?2:6;
                foreach(int side in new[]{-1,1})
                {
                    V Jaw(int i,float t)
                    {
                        int column=(Sides+side*i)%Sides;
                        float level=Mathf.Lerp(line[i],low[i],t);
                        int k=1;
                        while(k<rows.Length-1 && level>rows[k][column].p.y)++k;
                        var a=rows[k-1][column].p;var b=rows[k][column].p;
                        Vector3 point=Vector3.Lerp(a,b,Mathf.InverseLerp(a.y,b.y,level));
                        float center=Mathf.Clamp01(1-i*.20f);
                        point.x*=1.067f;
                        point.z+=.006f+.0035f*t;
                        if(i>=4)point.x+=side*.0025f;
                        if(i==6){point.z-=.006f;point.x*=.945f;}
                        if(t>.5f)
                        {
                            float end=(t-.5f)*2;
                            point.z+=end*(.028f*center-.015f*(1-center));
                            point.x+=side*end*Mathf.Min(i,2)*.0085f*Mathf.Clamp01((6-i)*.37f);
                            point.y=level-end*length*center;
                        }
                        return new V(point);
                    }
                    void Stitch(V a,V b,V c,V d,Ink paint)
                    {
                        if(side==1)Face(a,b,c,d,paint);else Face(b,a,d,c,paint);
                    }
                    for(int i=first;i<last;i++)
                    {
                        int j=i+1;
                        var a=Jaw(i,0);var b=Jaw(j,0);var c=Jaw(i,.53f);var d=Jaw(j,.53f);
                        var e=Jaw(i,1);var g=Jaw(j,1);
                        Stitch(c,d,b,a,i%2==0?Ink.Wave:Ink.Hair);
                        Stitch(e,g,d,c,i%2==0?Ink.Hair:Ink.Wave);
                        V In(V v)=>new V(new Vector3(v.p.x*.74f,v.p.y+.010f,v.p.z-.035f));
                        Stitch(In(e),In(g),g,e,Ink.Root);
                        if(i==first && sides)Stitch(In(e),e,a,In(a),Ink.Wave);
                        if(i==last-1)Stitch(g,In(g),In(b),b,Ink.Wave);
                    }
                }
                if(braid)
                {
                    Coil(new Vector3(0,-.141f,.111f),.030f,.021f,.029f,Ink.Wave);
                    Coil(new Vector3(0,-.157f,.114f),.022f,.009f,.020f,Ink.Bronze);
                    Coil(new Vector3(0,-.177f,.117f),.022f,.021f,.020f,Ink.Hair);
                }
            }
            if(moustache==null)return;
            bool thick=moustache=="Male_Moustache_Thick" || moustache=="Male_Moustache_Mutton";
            bool longEnds=moustache=="Male_Moustache_Long" || moustache=="Male_Moustache_Mutton";
            float reach=moustache=="Male_Moustache_Short"?.027f:longEnds?.044f:.035f;
            float radius=thick?.009f:moustache=="Male_Moustache_Thin"?.003f:.0055f;
            foreach(int s in new[]{-1,1})
            {
                Strand(new[]{On(.0008f*s,-.056f,.003f).p,On(s*.011f,-.055f,.006f).p,
                    On(s*reach*.79f,-.059f,.005f).p,On(s*reach,-.065f,.005f).p,
                    On(s*reach*(longEnds?1.13f:1.04f),longEnds?-.083f:-.068f,.003f).p},
                    new[]{radius*.51f,radius*.92f,radius,radius*.78f,.0015f},.91f,Ink.Hair);
            }
        }
    }
}
