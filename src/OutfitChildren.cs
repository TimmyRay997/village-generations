#if VG_WARDROBE
using UnityEngine;

namespace VillageGenerations
{
    internal sealed partial class OutfitPattern
    {
        private void Child()
        {
            bool smock=cut==OutfitCut.Smock;
            bool older=cut==OutfitCut.Apprentice;
            float pad=(winter?.008f:0f)+(smock?.012f:0f);
            float seam=waist.y+(smock?.06f:older?.0f:.035f);
            float hem=hip.y-(smock?.425f:older?.164f:.263f);
            float width=(smock?.209f:older?.175f:.188f)+pad;
            Point[] Bottom(float level,float w,float depth,float t)
            {
                var row=Ring(level,.008f,w,depth,W(pelvis));
                for(int i=0;i<row.Length;i++)
                {
                    float side=row[i].Pos.x/w;
                    row[i].Weight=Skirt(side,t);
                    row[i].Pos.y+=.023f*side*side;
                }
                return row;
            }
            var bottom=Bottom(hem,width,.154f+pad,1f);
            var border=Bottom(hem+.028f,width-.003f,.151f+pad,1f);
            var stripe=Bottom(hem+.042f,width-.004f,.150f+pad,.96f);
            var below=Bottom(hip.y-.05f,(smock?.174f:.159f)+pad,(smock?.149f:.122f)+pad,.36f);
            var middle=W(spine,mid,smock?.52f:.19f);
            var belt=Ring(seam-.025f,.012f,(smock?.170f:.136f)+pad,(smock?.144f:.111f)+pad,middle);
            var topBelt=Ring(seam+.015f,.012f,(smock?.168f:.134f)+pad,(smock?.141f:.110f)+pad,middle);
            var torso=Ring(rib.y+.012f,.012f,(smock?.163f:.150f)+pad,(smock?.136f:.121f)+pad,W(mid));
            var chestRow=Ring(shoulder.y+.011f,-.008f,.171f+pad,.125f+pad,W(chest));
            var sleeve=Anchor(Bone("R_UpperArm"));
            var shoulderRow=Ring(sleeve.y-.018f,-.023f,.187f+pad,.111f+pad,W(chest));
            var edge=Ring(sleeve.y+.038f,-.029f,.143f+pad,.089f+pad,W(chest));
            var collar=Ring(sleeve.y+.080f,-.031f,.086f+pad,.080f+pad,W(chest,neck,.20f));
            var neckBottom=Ring(sleeve.y+.076f,-.031f,.063f,.059f,W(chest,neck,.25f));
            var neckTop=Ring(throat.y+.015f,throat.z,.063f,.063f,W(neck));
            Cap(bottom,Dye.Shadow,false);
            Band(bottom,border,Dye.Hem);Band(border,stripe,Dye.Trim);Band(stripe,below,Dye.Weave);Band(below,belt,Dye.Weave);
            Band(belt,topBelt,smock?Dye.Weave:Dye.Leather);
            Band(topBelt,torso,Dye.Weave);Band(torso,chestRow,Dye.Weave);Band(chestRow,shoulderRow,Dye.Weave);
            Band(shoulderRow,edge,Dye.Weave);Band(edge,collar,Dye.Weave);Band(collar,neckBottom,Dye.Hem);Band(neckBottom,neckTop,Dye.Skin);
            Cap(neckTop,Dye.Skin,true);

            // A folded linen collar replaces the adult V-neck. The two leaves
            // meet at an offset brass pin, just below the inherited face.
            var cape=Ring(sleeve.y+.053f,-.013f,.207f+pad,.143f+pad,W(chest));
            var lining=Ring(sleeve.y+.071f,-.018f,.197f+pad,.135f+pad,W(chest));
            var throatEdge=Ring(sleeve.y+.099f,-.026f,.085f+pad,.078f+pad,W(chest,neck,.2f));
            for(int i=0;i<cape.Length;i++)
            {
                float front=Mathf.Max(0,Mathf.Cos(i*2f*Mathf.PI/cape.Length));
                float dip=front*front*(smock?.136f:.100f);
                cape[i].Pos.y-=dip;lining[i].Pos.y-=dip;
                cape[i].Pos.z+=front*.018f;lining[i].Pos.z+=front*.019f;
            }
            Band(cape,lining,winter?Dye.Trim:Dye.Wool);Band(lining,throatEdge,winter?Dye.Wool:Dye.Linen);
            Band(throatEdge,collar,Dye.Wool);
            if(!smock)Clasp(seam-.005f,.126f+pad,.027f,middle);
            Clasp(sleeve.y-(smock?.060f:.025f),.145f+pad,.018f,W(chest));
            foreach(bool right in new[]{false,true})
            {
                Sleeve(right,smock,older);
                Leg(right,smock,older);
            }
        }

        private void Sleeve(bool right,bool small,bool older,bool maternity=false)
        {
            string side=right?"R_":"L_";
            int upper=Bone(side+"UpperArm"),lower=Bone(side+"Forearm"),hand=Bone(side+"Hand");
            var a=Anchor(upper);var b=Anchor(lower);var c=Anchor(hand);
            Vector3 axis=(c-a).normalized;
            Frame(axis,out var x,out var z);
            float pad=(small?.008f:0f)+(winter?.006f:0f)-(maternity?.008f:0f);
            Point[] Row(Vector3 p,float w,float d,BoneWeight bw)=>Oval(p,x*w,z*d,bw,8);
            // Stitch the inside of the sleeve to the torso, even when the
            // arm is moving independently on the maternity pose overlay.
            var inward=Vector3.right*(right?-.037f:.037f);
            var start=Row(a+inward+Vector3.up*.016f,.040f,.055f,W(chest));
            var round=Row(a+inward*.35f,.065f+pad,.069f+pad,W(chest,upper,.48f));
            var cap=Row(a+axis*.080f,.070f+pad,.071f+pad,W(upper));
            var fold=Row(a+axis*.116f,.065f+pad,.066f+pad,W(upper));
            var elbow=Row(b,.054f+pad,.055f+pad,W(upper,lower,.48f));
            var low=Row(b+axis*.060f,.055f+pad,.056f+pad,W(lower));
            var cuff=Row(c-axis*.071f,.043f+pad,.045f+pad,W(lower));
            var wrist=Row(c-axis*.008f,maternity&&!winter?.029f:.045f+pad,maternity&&!winter?.031f:.048f+pad,W(lower,hand,.10f));
            var fabric=maternity?Dye.Skirt:Dye.Weave;
            Cap(start,fabric,false);
            Band(start,round,fabric);Band(round,cap,fabric);Band(cap,fold,maternity?Dye.Skirt:Dye.Hem);
            var under=maternity?Dye.Skirt:winter?Dye.Shade:Dye.Linen;
            var forearm=maternity && !winter?Dye.Skin:under;
            Band(fold,elbow,under);Band(elbow,low,maternity?Dye.Wool:under);Band(low,cuff,forearm);
            Band(cuff,wrist,maternity?forearm:older?Dye.Leather:Dye.Wool);Cap(wrist,forearm,true);
            // The hand follows the original hand joint so the grip and held item
            // keep their native anchor. Short faceted fingers read as a mitten.
            var baseHand=Row(c-axis*.019f,maternity?.027f:.036f,maternity?.030f:.038f,W(hand));
            var palm=Row(c+axis*.061f,maternity?.023f:.037f,maternity?.039f:.047f,W(hand));
            var tip=Row(c+axis*.123f,maternity?.014f:.027f,maternity?.031f:.035f,W(hand));
            var end=Row(c+axis*.137f,maternity?.010f:.019f,maternity?.022f:.028f,W(hand));
            var skin=winter && !maternity?Dye.Leather:Dye.Skin;
            Cap(baseHand,skin,false);Band(baseHand,palm,skin);Band(palm,tip,skin);Band(tip,end,skin);Cap(end,skin,true);
            var thumb=Row(c+axis*.035f+z*.033f,maternity?.015f:.020f,maternity?.016f:.020f,W(hand));
            var thumbEnd=Row(c+axis*.085f+z*(maternity?.049f:.059f),maternity?.010f:.014f,maternity?.011f:.014f,W(hand));
            Cap(thumb,skin,false);Band(thumb,thumbEnd,skin);Cap(thumbEnd,skin,true);
        }

        private void Leg(bool right,bool small,bool older,bool maternity=false)
        {
            string side=right?"R_":"L_";
            int thigh=Bone(side+"Thigh"),calf=Bone(side+"Calf"),foot=Bone(side+"Foot");
            Vector3 a=Anchor(thigh),b=Anchor(calf),c=Anchor(foot);
            float pad=small?.010f:.003f;
            Point[] Row(Vector3 p,float w,float d,BoneWeight bw) => Oval(p,Vector3.right*w,Vector3.forward*d,bw,8);
            if(!maternity)
            {
                // Start the breeches just inside the tunic. Legs above that
                // point would cut through the cloth at steep hip angles.
                float t=small?.71f:older?.15f:.37f;
                var top=Row(Vector3.Lerp(a,b,t),.067f+pad,.077f+pad,W(thigh));
                var fold=Row(Vector3.Lerp(a,b,.87f),.063f+pad,.074f+pad,W(thigh));
                var knee=Row(b,.055f+pad,.063f+pad,W(thigh,calf,.55f));
                var ankle=Row(Vector3.Lerp(b,c,.91f),.042f+pad,.050f+pad,W(calf));
                Band(ankle,knee,Dye.Wool);Band(knee,fold,Dye.Shade);Band(fold,top,Dye.Legging);
                Cap(top,Dye.Legging,true);
            }
            var shaft=Vector3.Lerp(c,b,maternity?.39f:older || winter?.66f:.43f);
            var rim=Row(shaft,.067f+pad,.071f+pad,W(calf));
            var cuff=Row(shaft-Vector3.up*.048f,.070f+pad,.075f+pad,W(calf));
            var heel=Row(c+Vector3.up*.040f,.055f+pad,.067f+pad,W(calf,foot,.5f));
            Band(cuff,rim,Dye.Cord);Band(heel,cuff,Dye.Leather);Cap(rim,Dye.Leather,true);
            var toe=c+Vector3.forward*(small?.066f:.072f);
            var sole=Row(new Vector3(toe.x,.006f,toe.z),.067f+pad,.135f,W(foot));
            var leather=Row(new Vector3(toe.x,.031f,toe.z),.067f+pad,.135f,W(foot));
            var front=Row(new Vector3(toe.x,.075f,toe.z-.005f),.063f+pad,.125f,W(foot));
            Cap(sole,Dye.Shadow,false);Band(sole,leather,Dye.Shadow);Band(leather,front,Dye.Leather);Band(front,heel,Dye.Leather);
        }
    }
}
#endif
