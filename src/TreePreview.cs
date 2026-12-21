#if TREE_PREVIEW
using System;
using System.Collections.Generic;
using UnityEngine;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private const float StepX = 186, StepY = 130, CardWidth = 162, CardHeight = 68;
        private sealed class TreeCard
        {
            public string Id, Role;
            public float X, Y;
            public GUIContent Text;
            public bool Historical;
            public bool Fitted;
        }
        private sealed class TreePlan
        {
            public readonly List<TreeCard> Cards = new List<TreeCard>();
            public readonly List<Rect> Lines = new List<Rect>();
            public float Width, Height, FocusX;
            private readonly Dictionary<string,List<string>> descendants = new Dictionary<string,List<string>>();
            private readonly HashSet<string> shown = new HashSet<string>();
            private readonly SaveState state;
            private void H(float a,float b,float y) => Lines.Add(new Rect(Math.Min(a,b), y, Math.Abs(a-b)+2,2));
            private void V(float x,float a,float b) => Lines.Add(new Rect(x,Math.Min(a,b),2,Math.Abs(a-b)+2));
            private void Branch(float x, float y, float to)
            {
                float joint = y + CardHeight + 28;
                V(x,y+CardHeight,joint); H(x,to,joint); V(to,joint,y+StepY);
            }

            private void Card(string id,string role,float x,float y)
            {
                if (String.IsNullOrEmpty(id) || !shown.Add(id)) return;
                Cards.Add(new TreeCard{Id=id,Role=role,X=x,Y=y});
                Height = Math.Max(Height,y+CardHeight+18);
            }

            private float Unit(string id,string role,float center,float y)
            {
                string mate = GetActiveSpouseId(state,id);
                bool pair = !String.IsNullOrEmpty(mate) && !shown.Contains(mate) && mate!=id;
                float own = pair ? center - StepX/2 : center;
                Card(id,role,own,y);
                if (pair)
                {
                    Card(mate,role=="本人"?"配偶":"子女的配偶",center+StepX/2,y);
                    H(own+CardWidth/2,center+StepX/2-CardWidth/2,y+CardHeight/2);
                }
                return own;
            }

            private List<string> Children(string id) =>
                descendants.TryGetValue(id,out var children) ? children : new List<string>();

            // Use the couple junction only when every displayed child belongs to both
            // partners. Otherwise the line must leave the known parent's own card.
            private float ParentAnchor(string id,float own,float center,float y)
            {
                if(own==center || Children(id).Count==0) return own;
                var spouseKids=Children(GetActiveSpouseId(state,id));
                foreach(string child in Children(id))
                    if(!spouseKids.Contains(child)) return own;
                V(center,y+CardHeight/2,y+CardHeight);
                return center;
            }

            public TreePlan(SaveState s,string person)
            {
                state=s;
                var parents=new List<string>();
                string mother=null;
                foreach (var link in s.FamilyLinks)
                {
                    if (link==null || String.IsNullOrEmpty(link.ChildId)) continue;
                    if(link.ChildId==person && mother==null)
                    {
                        // Before MotherId was added the mod recorded both parents in mother-first order.
                        mother=!String.IsNullOrEmpty(link.MotherId) ? link.MotherId :
                            link.ParentIds?.Count==2 ? link.ParentIds[0] : null;
                    }
                    var ids=new List<string>();
                    if(link.ParentIds!=null) ids.AddRange(link.ParentIds);
                    if(!String.IsNullOrEmpty(link.MotherId)) ids.Add(link.MotherId);
                    foreach(var id in ids)
                    {
                        if(String.IsNullOrEmpty(id) || id==link.ChildId) continue;
                        if(link.ChildId==person && !parents.Contains(id)) parents.Add(id);
                        if(!descendants.TryGetValue(id,out var list)) descendants[id]=list=new List<string>();
                        if(!list.Contains(link.ChildId)) list.Add(link.ChildId);
                    }
                }
                float total=0;
                var widths=new Dictionary<string,float>();
                foreach(string child in Children(person))
                {
                    int pair=String.IsNullOrEmpty(GetActiveSpouseId(s,child))?1:2;
                    float span=StepX*Math.Max(pair,Children(child).Count)+24;
                    widths[child]=span;
                    total+=span;
                }
                Width=Math.Max(total+16,StepX*Math.Max(3,parents.Count+1));
                float row=parents.Count==0?16:16+StepY;
                FocusX=Unit(person,"本人",Width/2,row);
                float origin=ParentAnchor(person,FocusX,Width/2,row);
                for(int i=0;i<parents.Count;i++)
                {
                    float x=FocusX+(i-(parents.Count-1)*0.5f)*StepX;
                    string role=mother==null?"父母":parents[i]==mother?"母亲":parents.Count==2?"父亲":"父母";
                    if(shown.Contains(parents[i])) continue;
                    Card(parents[i],role,x,16);
                    Branch(x,16,FocusX);
                }
                float cursor=(Width-total)/2;
                foreach(string child in Children(person))
                {
                    float center=cursor+widths[child]/2;
                    cursor+=widths[child];
                    if(shown.Contains(child)) continue;
                    float own=Unit(child,"子女",center,row+StepY);
                    Branch(origin,row,own);
                    float childOrigin=ParentAnchor(child,own,center,row+StepY);
                    var kids=Children(child);
                    for(int i=0;i<kids.Count;i++)
                    {
                        if(shown.Contains(kids[i])) continue;
                        float x=center+(i-(kids.Count-1)*0.5f)*StepX;
                        Card(kids[i],"孙辈",x,row+2*StepY);
                        Branch(childOrigin,row+StepY,x);
                    }
                }
            }
        }

        private TreePlan plan;
        private Vector2 treeScroll;
        private bool centerTree, treeDirty;
        private GUIStyle cardStyle, treeTitle, treeHint;
        private static readonly Color TreeInk = new Color(0.06f,0.108f,0.13f,0.975f);
        private static readonly Color TreeGold = new Color(0.88f,0.725f,0.46f);

        private static void PanelFill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=old;
        }

        private void PrepareTreeStyles()
        {
            if (cardStyle!=null) return;
            cardStyle=new GUIStyle(GUI.skin.button) {fontSize=15,wordWrap=false,richText=false,
                alignment=TextAnchor.MiddleCenter,clipping=TextClipping.Clip,padding=new RectOffset(5,5,4,4)};
            treeTitle=new GUIStyle(GUI.skin.label) {fontSize=17,alignment=TextAnchor.MiddleLeft};
            treeTitle.normal.textColor=TreeGold;
            treeHint=new GUIStyle(GUI.skin.label) {fontSize=14,alignment=TextAnchor.MiddleLeft,wordWrap=true,richText=false};
        }

        private void FitCard(TreeCard card)
        {
            if(card.Fitted) return;
            card.Fitted=true;
            string text=card.Text.text;
            int split=text.IndexOf('\n');
            if(split<0 || cardStyle.CalcSize(card.Text).x<=CardWidth) return;
            string name=text.Substring(split+1);
            var chars=System.Globalization.StringInfo.ParseCombiningCharacters(name);
            for(int i=chars.Length-1;i>0;i--)
            {
                card.Text.text=text.Substring(0,split+1+chars[i])+"…";
                if(cardStyle.CalcSize(card.Text).x<=CardWidth) return;
            }
            card.Text.text=text;
        }
        private readonly List<TreeCard> formerPartners = new List<TreeCard>();
        private int formerIndex;

        private static string ProfileLabel(string id, string role, FamilyProfile profile, bool present)
        {
            string status=DepartureLabel(profile);
            if(status==null && !present) status=profile==null?"暂无资料":"最后记录";
            string age=profile!=null && profile.Age>0 ? profile.Age+" 岁" : "";
            string label=role+(status==null?"":" · "+status);
            if(age.Length>0) label+=" · "+age;
            return label+"\n"+(profile?.Name??"#"+id);
        }

        private static List<string> FormerPartners(SaveState s,string id)
        {
            var result=new List<string>();
            string spouse=GetActiveSpouseId(s,id);
            for(int i=s.Relationships.Count-1;i>=0;i--)
            {
                var r=s.Relationships[i];
                if(!r.Ended) continue;
                string other=r.PersonA==id?r.PersonB:r.PersonB==id?r.PersonA:null;
                if(!String.IsNullOrEmpty(other) && other!=spouse && other!=id && !result.Contains(other))
                    result.Add(other);
            }
            return result;
        }

        private void BuildPedigreeView(SaveState state,string id,IList<object> workers)
        {
            var next=new TreePlan(state,id);
            formerPartners.Clear();
            formerIndex=0;
            foreach(string other in FormerPartners(state,id))
            {
                var who=FindWorkerById(workers,other);
                FamilyProfile previous=null;
                state.Profiles?.TryGetValue(other,out previous);
                string name=GetFamilyDisplayName(who,previous?.Name??"#"+other);
                formerPartners.Add(new TreeCard{Id=other,Text=new GUIContent("前配偶 · "+name)});
            }
            foreach(var card in next.Cards)
            {
                var worker=FindWorkerById(workers,card.Id) as NSMedieval.State.HumanoidInstance;
                if(worker!=null) CaptureProfile(state,worker);
                FamilyProfile profile=null;
                state.Profiles?.TryGetValue(card.Id,out profile);
                card.Historical=DepartureLabel(profile)!=null;
                string label=ProfileLabel(card.Id,card.Role,profile,worker!=null);
                string tip=(profile?.Name??"#"+card.Id)+"   "+(profile?.Occupation??"暂无职业资料");
                card.Text=new GUIContent(label,tip);
            }
            plan=next;
            centerTree=true;
        }

        private void DrawPedigreeWindow()
        {
            if(plan==null){familyTreePerson=null;return;}
            float w=Math.Min(Screen.width-40,1140), h=Math.Min(Screen.height-140,680);
            float start=formerPartners.Count>0?92:54;
            var view=new Rect(12,start,w-24,h-start-54);
            PrepareTreeStyles();
            GUI.BeginGroup(new Rect(20,120,w,h));
            PanelFill(new Rect(0,0,w,h),TreeInk);
            PanelFill(new Rect(0,0,w,2),TreeGold);
            PanelFill(new Rect(12,h-50,w-24,1),new Color(0.37f,0.43f,0.43f));
            GUI.Label(new Rect(18,10,w-300,34),"家谱   /   点击人物切换视角",treeTitle);
            if(GUI.Button(new Rect(w-276,10,106,32),"回到中心")) centerTree=true;
            if(GUI.Button(new Rect(w-160,10,144,32),"返回家庭名单")) {familyTreePerson=null;refreshFamilyRows=true;}
            string selected=null;
            if(formerPartners.Count>0)
            {
                var former=formerPartners[formerIndex];
                if(GUI.Button(new Rect(18,50,268,32),former.Text)) selected=former.Id;
                if(formerPartners.Count>1 && GUI.Button(new Rect(292,50,130,32),"下一位 "+(formerIndex+1)+"/"+formerPartners.Count))
                    formerIndex=(formerIndex+1)%formerPartners.Count;
            }
            float offset=Math.Max(0,(view.width-20-plan.Width)/2);
            if(centerTree)
            {
                treeScroll=new Vector2(Math.Max(0,plan.FocusX-view.width/2),0);
                centerTree=false;
            }
            string hint="横线连接配偶，向下的分支连接亲生子女。悬停查看职业。";
            treeScroll=GUI.BeginScrollView(view,treeScroll,new Rect(0,0,Math.Max(view.width-20,plan.Width),plan.Height));
            Color previous=GUI.color;
            GUI.color=TreeGold;
            if(Event.current.type==EventType.Repaint)
                foreach(var line in plan.Lines)
                    if (line.xMax+offset>=treeScroll.x && line.x+offset<=treeScroll.x+view.width &&
                        line.yMax>=treeScroll.y && line.y<=treeScroll.y+view.height)
                        GUI.DrawTexture(new Rect(line.x+offset,line.y,line.width,line.height),Texture2D.whiteTexture);
            GUI.color=previous;
            Color bg=GUI.backgroundColor;
            foreach(var card in plan.Cards)
            {
                Rect r=new Rect(offset+card.X-CardWidth/2,card.Y,CardWidth,CardHeight);
                if(r.xMax<treeScroll.x || r.x>treeScroll.x+view.width ||
                    r.yMax<treeScroll.y || r.y>treeScroll.y+view.height) continue;
                FitCard(card);
                bool focus=card.Id==familyTreePerson;
                PanelFill(r,focus?new Color(0.1f,0.37f,0.32f):new Color(0.12f,0.21f,0.23f));
                if(focus) PanelFill(new Rect(r.x,r.y,r.width,3),TreeGold);
                GUI.backgroundColor=focus?new Color(0.4f,0.95f,0.81f):bg;
                GUI.color=card.Historical?new Color(0.76f,0.76f,0.76f):previous;
                if(GUI.Button(r,card.Text,cardStyle)) selected=card.Id;
                if(r.Contains(Event.current.mousePosition)) hint=card.Text.tooltip;
            }
            GUI.backgroundColor=bg;
            GUI.color=previous;
            GUI.EndScrollView();
            GUI.Label(new Rect(18,h-47,w-36,44),hint,treeHint);
            GUI.EndGroup();
            if(selected!=null) RefreshFamilyTree(selected);
        }
    }
}
#endif
