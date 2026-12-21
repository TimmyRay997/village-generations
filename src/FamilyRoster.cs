#if VG_NEXT && !REPRODUCTION_TEST
using System;
using System.Globalization;
using UnityEngine;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private const float RosterRowHeight=38f;
        private readonly Color rosterAccent=new Color(.40f,.91f,.78f);
        private readonly Color rosterStripe=new Color(.13f,.21f,.235f,.68f);
        private Vector2 rosterScroll;
        private GUIStyle rosterText;
        private string rosterHeading, rosterStatus;
        private GUIContent rosterA,rosterB;
        private bool canWed,canDivorce;

        private void ResetRosterDisplay()
        {
            rosterScroll=Vector2.zero;
            rosterHeading=rosterStatus=null;
            rosterA=rosterB=null;
            canWed=canDivorce=false;
        }

        // Measure once when a row first enters the scroll window. Never cut a
        // surrogate pair or a combining sequence. A hover reveals the full text.
        private GUIContent RosterLabel(string text,float width)
        {
            var result=new GUIContent(text);
            if(rosterText.CalcSize(result).x<=width)return result;
            int[] chars=StringInfo.ParseCombiningCharacters(text);
            int lo=0,hi=chars.Length-1;
            while(lo<hi)
            {
                int mid=(lo+hi+1)/2;
                result.text=text.Substring(0,chars[mid])+"…";
                if(rosterText.CalcSize(result).x<=width)lo=mid;
                else hi=mid-1;
            }
            if(chars.Length!=0)result.text=text.Substring(0,chars[lo])+"…";
            return result;
        }

        private void DescribePair()
        {
            bool a=false,b=false;
            foreach(var row in familyMenuRows)
            {
                if(row.TreeOnly)continue;
                if(row.Id==selectedPartnerA)a=true;
                if(row.Id==selectedPartnerB)b=true;
            }
            if(!a)selectedPartnerA=String.Empty;
            if(!b)selectedPartnerB=String.Empty;
            RefreshMarriageBlock();
            rosterA=RosterLabel(a?"A  ·  "+GetWorkerDisplayNameById(selectedPartnerA):"A  ·  未选择",210);
            rosterB=RosterLabel(b?"B  ·  "+GetWorkerDisplayNameById(selectedPartnerB):"B  ·  未选择",210);
            canDivorce=a && runtimeState!=null && !String.IsNullOrEmpty(GetActiveSpouseId(runtimeState,selectedPartnerA));
            bool marriedB=b && runtimeState!=null && !String.IsNullOrEmpty(GetActiveSpouseId(runtimeState,selectedPartnerB));
            canWed=a && b && !canDivorce && !marriedB && marriageBlock==null && !familyRosterReadOnly;
            rosterStatus=familyRosterReadOnly?"远征期间仅可查看家谱，回到主聚落后再婚配。":
                marriageBlock??(canDivorce || marriedB?"已有配偶。要解除婚姻，请将当事人选为 A。":
                    canWed?"已选两人，点击「结婚」举行仪式。":"用 A 和 B 选择两人，或点「家谱」查看亲属。");
        }

        private void DrawFamilyRoster()
        {
            PrepareTreeStyles();
            if(rosterText==null)
                rosterText=new GUIStyle(GUI.skin.label){fontSize=14,alignment=TextAnchor.MiddleLeft,
                    wordWrap=false,richText=false,clipping=TextClipping.Clip};
            if(refreshFamilyRows || rosterHeading==null)
            {
                refreshFamilyRows=false;
                RefreshCompactFamily();
                rosterHeading="家庭名单  ·  "+familyMenuRows.Count+" 人";
                DescribePair();
            }
            float h=Math.Min(Screen.height-140,650);
            float top=familyRosterReadOnly?48:82;
            float bottom=familyRosterReadOnly?54:88;
            var view=new Rect(12,top,446,h-top-bottom);
            GUI.BeginGroup(new Rect(20,120,470,h));
            PanelFill(new Rect(0,0,470,h),TreeInk);
            PanelFill(new Rect(0,0,470,2),TreeGold);
            GUI.Label(new Rect(16,8,198,32),rosterHeading,treeTitle);
            if(GUI.Button(new Rect(215,9,73,30),"刷新"))refreshFamilyRows=true;
            if(GUI.Button(new Rect(294,9,86,30),"返回设置")){
                compactFamilyOpen=false;
                compactSettingsScroll=Vector2.zero;
            }
            if(GUI.Button(new Rect(386,9,70,30),"关闭"))compactSettingsOpen=false;
            if(!familyRosterReadOnly){
                GUI.Label(new Rect(16,43,210,32),rosterA,rosterText);
                GUI.Label(new Rect(239,43,210,32),rosterB,rosterText);
            }
            float length=familyMenuRows.Count*RosterRowHeight;
            rosterScroll.y=Mathf.Clamp(rosterScroll.y,0f,Math.Max(0,length-view.height));
            bool hover=view.Contains(Event.current.mousePosition);
            string hint=familyReadNotice??rosterStatus;
            rosterScroll=GUI.BeginScrollView(view,rosterScroll,new Rect(0,0,422,Math.Max(length,view.height)));
            int first=Math.Max(0,Mathf.FloorToInt(rosterScroll.y/RosterRowHeight));
            int end=Math.Min(familyMenuRows.Count,Mathf.CeilToInt((rosterScroll.y+view.height)/RosterRowHeight));
            string show=null;
            Color previous=GUI.backgroundColor;
            for(int i=first;i<end;i++)
            {
                var row=familyMenuRows[i];
                float y=i*RosterRowHeight;
                bool selectedA=row.Id==selectedPartnerA;
                bool selectedB=row.Id==selectedPartnerB;
                var stripe=new Rect(0,y,422,RosterRowHeight-1);
                if((i&1)==0)PanelFill(stripe,rosterStripe);
                if(selectedA || selectedB)PanelFill(new Rect(0,y+3,3,31),rosterAccent);
                if(hover && stripe.Contains(Event.current.mousePosition))hint=row.Label;
                float textWidth=row.TreeOnly?340:260;
                if(row.Display==null)row.Display=RosterLabel(row.Label,textWidth);
                GUI.Label(new Rect(7,y,textWidth,36),row.Display,rosterText);
                if(!row.TreeOnly && !familyRosterReadOnly)
                {
                    GUI.backgroundColor=selectedA?rosterAccent:previous;
                    if(GUI.Button(new Rect(269,y+3,35,30),"A")){
                        SelectPartner(true,selectedA?String.Empty:row.Id);
                        DescribePair();
                    }
                    GUI.backgroundColor=selectedB?rosterAccent:previous;
                    if(GUI.Button(new Rect(308,y+3,35,30),"B")){
                        SelectPartner(false,selectedB?String.Empty:row.Id);
                        DescribePair();
                    }
                    GUI.backgroundColor=previous;
                }
                if(GUI.Button(new Rect(350,y+3,70,30),"家谱"))show=row.Id;
            }
            GUI.EndScrollView();
            PanelFill(new Rect(12,h-bottom+1,446,1),TreeGold);
            GUI.Label(new Rect(16,h-bottom+3,438,42),hint,treeHint);
            if(!familyRosterReadOnly){
                bool enabled=GUI.enabled;
                GUI.enabled=enabled && canWed;
                if(GUI.Button(new Rect(14,h-41,164,32),"结婚 · Wedding")){
                    MarrySelectedWorkers();refreshFamilyRows=true;
                }
                GUI.enabled=enabled && canDivorce;
                if(GUI.Button(new Rect(185,h-41,164,32),"离婚 · Divorce A")){
                    DivorceSelectedWorker();refreshFamilyRows=true;
                }
                GUI.enabled=enabled;
                if(GUI.Button(new Rect(356,h-41,100,32),"清空选择")){
                    selectedPartnerA=selectedPartnerB=String.Empty;
                    DescribePair();
                }
            }
            GUI.EndGroup();
            if(show!=null)RefreshFamilyTree(show);
        }
    }
}
#endif
