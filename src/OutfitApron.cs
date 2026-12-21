#if VG_WARDROBE
using System;
using UnityEngine;

namespace VillageGenerations
{
    internal sealed partial class OutfitPattern
    {
        private static Color RGB(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        internal static Texture2D Palette(MaterialPropertyBlock native,int id,OutfitCut cut,bool winter)
        {
            Color skin=native.GetColor("_SkinColor");
            if(skin.a<.1f)skin=RGB(0xBE9276);
            bool mom=cut==OutfitCut.Early || cut==OutfitCut.Expecting || cut==OutfitCut.Late;
            Color linen=native.GetColor("_primary_color");
            // Armour can tint the primary channel gold or iron. The overdress
            // uses its own natural linen colour regardless of the item underneath.
            if(mom)linen=winter?RGB(0xCABFA7):RGB(0xE2D9C6);
            if(linen.a<.1f)linen=RGB(0xDED1B3);
            // Plant-dye colours chosen for separation even in the blue night light.
            Color dye;
            if(mom)dye=winter?RGB(0x4F7576):RGB(0x6E9E99);
            else
            {
                // Stable per villager, independent of sex and of the simulation RNG.
                switch((uint)id%6)
                {
                    case 0:dye=RGB(0x719066);break;
                    case 1:dye=RGB(0xAD7C36);break;
                    case 2:dye=RGB(0x914F56);break;
                    case 3:dye=RGB(0x517F9C);break;
                    case 4:dye=RGB(0xB76A47);break;
                    default:dye=RGB(0x80688D);break;
                }
            }
            if(!mom && winter)dye*=.88f;
            dye.a=1;
            var raw=Color.Lerp(RGB(0xF5E3B9),linen,.28f);
            var shades=new Color[(int)Dye.Count];
            shades[(int)Dye.Linen]=raw;
            shades[(int)Dye.Shade]=Color.Lerp(dye,RGB(0x211F23),mom?.135f:.24f);
            shades[(int)Dye.Weave]=dye;
            shades[(int)Dye.Hem]=mom?RGB(0x3B615F):Color.Lerp(dye,RGB(0x1D2225),.40f);
            shades[(int)Dye.Cord]=RGB(0x9E502F);
            shades[(int)Dye.Leather]=RGB(0x67452F);
            shades[(int)Dye.Legging]=winter?RGB(0x6E5541):RGB(0x97846A);
            shades[(int)Dye.Skin]=skin;
            shades[(int)Dye.Trim]=RGB(0xE2B96E);
            shades[(int)Dye.Wool]=Color.Lerp(raw,RGB(0x86715C),.35f);
            shades[(int)Dye.Metal]=RGB(0xE2AE4B);
            shades[(int)Dye.Shadow]=RGB(0x453533);
            shades[(int)Dye.Skirt]=linen;
            var tex=new Texture2D(shades.Length,1,TextureFormat.RGBA32,false)
                {name="VG_Dyes_"+cut,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            try{tex.SetPixels(shades);tex.Apply(false,true);return tex;}
            catch{UnityEngine.Object.Destroy(tex);throw;}
        }

        // Dress panels are supported by the pelvis at the waist, then by the
        // nearer thigh. Give the centre fold some slack on long strides.
        private BoneWeight Skirt(float side,float drop)
        {
            float t=Mathf.Clamp01(drop);
            if(t<.001f)return W(pelvis);
            int a=Bone(side>=0?"R_Thigh":"L_Thigh");
            int b=Bone(side>=0?"L_Thigh":"R_Thigh");
            float across=Mathf.Clamp01(1f-Mathf.Abs(side)*2.5f)*.5f;
            if(across<.001f)return W(pelvis,a,t);
            float fa=(1f-across)*t,fb=across*t,fc=1-t;
            if(fc>=fa)return new BoneWeight{boneIndex0=pelvis,weight0=fc,boneIndex1=a,weight1=fa,boneIndex2=b,weight2=fb};
            if(fc>=fb)return new BoneWeight{boneIndex0=a,weight0=fa,boneIndex1=pelvis,weight1=fc,boneIndex2=b,weight2=fb};
            return new BoneWeight{boneIndex0=a,weight0=fa,boneIndex1=b,weight1=fb,boneIndex2=pelvis,weight2=fc};
        }

        // The apron, gown and under-hem share vertices in the tailoring pattern.
        // Only the colour of the panel changes. A second skirt can't poke through
        // during running, sitting or gathering. The legs drive the cloth directly.
        private void Apron(int size)
        {
            bool early=cut==OutfitCut.Early, late=cut==OutfitCut.Late;
            float pad=winter?.006f:0f;
            float build=Mathf.Clamp(size-1,-1,1);
            float y=hip.y;
            float bust=rib.y+.073f;
            const int around=20;
            int rightCalf=Bone("R_Calf"),leftCalf=Bone("L_Calf");
            int rightThigh=Bone("R_Thigh"),leftThigh=Bone("L_Thigh");

            BoneWeight Draping(float side,float drop)
            {
                if(drop<.20f)return Skirt(side,Mathf.Clamp01(drop/.20f));
                // Spread the front/rear pleats over both legs. Anchoring a
                // whole half to each calf makes a spike during long strides.
                float shin=Mathf.SmoothStep(0f,.99f,Mathf.InverseLerp(.32f,.695f,drop));
                float across=Mathf.Clamp01(1f-Mathf.Abs(side)*1.54f)*.5f;
                bool r=side>=0;
                int nearShin=r?rightCalf:leftCalf,farShin=r?leftCalf:rightCalf;
                int nearHip=r?rightThigh:leftThigh,farHip=r?leftThigh:rightThigh;
                if(across>.001f)
                {
                    bool bottom=shin>=.5f;
                    float a=bottom?shin:1-shin;
                    float b=1-a;
                    bool swap=a*across<b*(1-across);
                    int second=bottom?farShin:farHip, third=bottom?nearHip:nearShin;
                    return new BoneWeight {
                        boneIndex0=bottom?nearShin:nearHip,
                        boneIndex1=swap?third:second,boneIndex2=swap?second:third,
                        boneIndex3=bottom?farHip:farShin,weight0=a*(1-across),
                        weight1=swap?b*(1-across):a*across,weight2=swap?a*across:b*(1-across),weight3=b*across
                    };
                }
                return W(nearHip,nearShin,shin);
            }
            // The girth of the back and the side seams belongs to the underlying
            // dress. Add a separate, forward-facing volume for the abdomen. The
            // widest part sits lower than the waist and the skirt falls from it.
            Point[] Loop(float level,float width,float front,float back,BoneWeight support,
                float pleat=0f,float midDepth=0f,float lateDepth=0f,float lift=0f)
            {
                float extra=early?0f:late?lateDepth:midDepth;
                var row=new Point[around];
                for(int i=0;i<around;i++)
                {
                    float angle=i*(2f*Mathf.PI/around);
                    float side=Mathf.Sin(angle),cos=Mathf.Cos(angle);
                    float face=Mathf.Max(0,cos);
                    float ridge=pleat*((i&1)==1?-.7f:.34f);
                    float frontPanel=face*Mathf.Sqrt(face);
                    // Keep the person's frame, then add pregnancy volume only
                    // on the front. The shoulder cap and neck anchors are fixed.
                    float fit=build*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(bust-.04f,shoulder.y+.10f,level)));
                    float x=(width+pad+ridge+fit*.019f)*side;
                    float z=cos*((cos>=0?front:back)+pad+ridge+fit*.010f)+extra*frontPanel;
                    float drop=y-level;
                    if(drop>0f)
                    {
                        // Carry the under-bump fabric with the pelvis before the
                        // lower pleats begin to follow the two individual thighs.
                        float carry=Mathf.Clamp01(1f-drop/.34f);
                        drop=Math.Max(0f,drop-(early?.035f:.108f)*carry*frontPanel);
                    }
                    var influence=drop>0?Draping(side,drop):support;
                    float height=level-pleat*face+lift*frontPanel;
                    row[i]=new Point(new Vector3(x,height,z),influence);
                }
                return row;
            }
            void Sew(Point[] lower,Point[] higher,Dye panel,Dye outside,bool edging=true)
            {
                for(int i=0;i<around;i++)
                {
                    int j=(i+1)%around;
                    int col=Math.Min(i,around-1-i);
                    var color=col<3?panel:col==3 && edging?Dye.Shade:outside;
                    Panel(lower[i],lower[j],higher[j],higher[i],color);
                }
            }

            // End above the ankle. A long step can turn the boot through a
            // ground-length hem even when the calf itself stays inside it.
            var baseRow=Loop(.177f,.248f,.209f,.228f,W(pelvis),.016f,.007f,.019f,.009f);
            var border=Loop(.196f,.247f,.207f,.225f,W(pelvis),.016f,.007f,.019f,.009f);
            var shinRow=Loop(.290f,.235f,.191f,.204f,W(pelvis),.014f,.012f,.026f,.003f);
            var knee=Loop(y-.518f,.220f,.172f,.188f,W(pelvis),.013f,.014f,.031f);
            var edge=Loop(y-.496f,.218f,.170f,.186f,W(pelvis),.012f,.015f,.033f);
            var pipe=Loop(y-.487f,.217f,.169f,.185f,W(pelvis),.012f,.016f,.034f);
            var high=Loop(y-.461f,.215f,.167f,.183f,W(pelvis),.012f,.017f,.036f);
            var skirt=Loop(y-.271f,.194f,.151f,.160f,W(pelvis),.010f,.023f,.053f);
            var drape=Loop(y-.173f,.178f,.139f,.151f,W(pelvis),.007f,.030f,.076f);
            var low=Loop(y-.100f,.167f,.131f,.143f,W(pelvis),.003f,.044f,.100f);
            var under=Loop(y-.051f,.158f,.121f,.135f,W(pelvis),0,.060f,.129f);
            var belly=Loop(y+.002f,.151f,.112f,.126f,W(pelvis,spine,.16f),0,.075f,.146f);
            var crest=Loop(y+.058f,.138f,.105f,.117f,W(pelvis,spine,.68f),0,.075f,.138f);
            var upper=Loop(y+.114f,.126f,.098f,.109f,W(spine,mid,.39f),0,.063f,.113f);
            var arch=Loop(y+.170f,.118f,.093f,.104f,W(spine,mid,.86f),0,.037f,.075f);
            var gather=Loop(y+.214f,.119f,.094f,.105f,W(mid,chest,.09f),0,.017f,.032f);
            var belt=W(mid,chest,.22f);
            var trim=Loop(bust-.006f,.123f,.096f,.111f,belt,0,.006f,.012f,.008f);
            var binding=Loop(bust+.006f,.125f,.097f,.113f,belt,0,.003f,.007f,.008f);
            Cap(baseRow,Dye.Shadow,false);
            Band(baseRow,border,winter?Dye.Hem:Dye.Wool);Band(border,shinRow,Dye.Skirt);Band(shinRow,knee,Dye.Skirt);
            Sew(knee,edge,Dye.Hem,Dye.Skirt,false);Sew(edge,pipe,Dye.Trim,Dye.Skirt,false);
            Sew(pipe,high,Dye.Hem,Dye.Skirt,false);Sew(high,skirt,Dye.Weave,Dye.Skirt);
            var folds=new[]{skirt,drape,low,under,belly,crest,upper,arch,gather,trim};
            for(int k=0;k<folds.Length-1;k++)
            {
                int first=normals.Count;
                Sew(folds[k],folds[k+1],Dye.Weave,Dye.Skirt);
                // Keep the side-to-side facets but soften the row boundaries.
                // A hard horizontal crease reads as a separate belt in toon light.
                if(normals.Count-first!=4*around)continue;
                for(int i=0;i<around;i++)
                {
                    int j=(i+1)%around,idx=first+i*4;
                    Vector3 Surface(int row)
                    {
                        Vector3 across=folds[row][j].Pos-folds[row][i].Pos;
                        int lo=Math.Max(0,row-1),hi=Math.Min(folds.Length-1,row+1);
                        var rise=folds[hi][i].Pos+folds[hi][j].Pos-folds[lo][i].Pos-folds[lo][j].Pos;
                        return Vector3.Cross(across,rise).normalized;
                    }
                    var n=normals[idx];
                    normals[idx]=normals[idx+1]=Vector3.Lerp(n,Surface(k),.82f).normalized;
                    normals[idx+2]=normals[idx+3]=Vector3.Lerp(n,Surface(k+1),.82f).normalized;
                }
            }
            Band(trim,binding,Dye.Wool);

            // The pinafore straps are panels of the bodice, not floating strips.
            var breast=Loop(shoulder.y-.012f,.162f,.105f,.132f,W(mid,chest,.82f));
            var armhole=Loop(shoulder.y+.062f,.185f,.079f,.123f,W(chest));
            var shoulderEdge=Loop(shoulder.y+.104f,.176f,.057f,.105f,W(chest));
            var throatEdge=Ring(shoulder.y+.137f,-.031f,.090f,.078f,W(chest,neck,.1f),around);
            var neckline=Ring(shoulder.y+.146f,-.032f,.070f,.068f,W(chest,neck,.15f),around);
            var neckBottom=Ring(shoulder.y+.145f,-.032f,.054f,.055f,W(chest,neck,.2f),around);
            for(int i=0;i<around;i++)
            {
                float t=Mathf.Max(0,Mathf.Cos(i*2f*Mathf.PI/around));
                throatEdge[i].Pos.y-=.052f*t*t;
                neckline[i].Pos.y-=.052f*t*t;
                neckBottom[i].Pos.y-=.052f*t*t;
            }
            void Bodice(Point[] bottom,Point[] top)
            {
                for(int i=0;i<around;i++)
                {
                    int j=(i+1)%around;
                    int col=Math.Min(i,around-1-i);
                    var color=col==2 || col==7 ? Dye.Shade:Dye.Skirt;
                    Panel(bottom[i],bottom[j],top[j],top[i],color);
                }
            }
            Bodice(binding,breast);Bodice(breast,armhole);Bodice(armhole,shoulderEdge);
            Bodice(shoulderEdge,throatEdge);Band(throatEdge,neckline,Dye.Wool);Band(neckline,neckBottom,Dye.Skin);
            var neckTop=Ring(throat.y+.015f,throat.z,.060f,.061f,W(neck),around);
            Band(neckBottom,neckTop,Dye.Skin);Cap(neckTop,Dye.Skin,true);
            foreach(bool right in new[]{false,true})
            {
                Sleeve(right,false,false,true);
                Leg(right,false,false,true);
            }
        }

        private void Clasp(float y,float z,float size,BoneWeight joint)
        {
            Point P(float x,float h,float depth) => new Point(new Vector3(size*x,y+size*h,z+size*depth),joint);
            Panel(P(0,-1f,0),P(1f,0,0),P(0,1f,0),P(-1f,0,0),Dye.Metal);
            Panel(P(0,-.52f,.09f),P(.52f,0,.09f),P(0,.52f,.09f),P(-.52f,0,.09f),Dye.Leather);
        }
    }
}
#endif
