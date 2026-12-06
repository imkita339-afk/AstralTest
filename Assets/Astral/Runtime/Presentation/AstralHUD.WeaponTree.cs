using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The whole upgrade tree of one weapon: stage I at the top, the stage II branches under
    // it and each branch's stage III below. The same picture is used by the evolution modal
    // (pick one of the highlighted next nodes) and by the F1 admin tabs (equip any node), so
    // a player always sees where the current choice leads.
    public sealed partial class AstralHUD
    {
        sealed class WeaponTreeNode
        {
            public int Parent=-1,Depth;
            public Texture Picture;
            public string Name,Caption,Detail;
            public Color Hue;
            public Action Pick,Equip;
            // Filled by MarkWeaponTree.
            public bool Current,Taken,Available,Closed;
            public float X;
        }

        enum TreeMode { Evolution, Admin }

        readonly List<WeaponTreeNode> weaponTree=new List<WeaponTreeNode>();
        static readonly BowStage[] BowLeaves={BowStage.Well,BowStage.Chase,BowStage.Barrier,BowStage.Glade};
        GUIStyle treeName,treeCaption,treeBadge,treeBadgeLarge,treeState,treeStateLeft,treeNameLeft,treeCaptionLeft,treeDetailTitle,treeDetailBody;
        int treeHover=-1;

        int TreeAdd(Texture picture,int parent,string name,string caption,string detail,Color hue,Action pick,Action equip)
        {
            int depth=parent<0 ? 0 : weaponTree[parent].Depth+1;
            weaponTree.Add(new WeaponTreeNode{Parent=parent,Depth=depth,Picture=picture,Name=name,Caption=caption,Detail=detail,Hue=hue,Pick=pick,Equip=equip});
            return weaponTree.Count-1;
        }

        // Builds the tree for a form and returns the index of the player's current node
        // (-1 when the player does not carry this form).
        int BuildWeaponTree(WeaponForm form)
        {
            weaponTree.Clear();
            int tier=Player.Evolution.Value,current=-1;
            bool carried=Player.Form.Value==form;
            switch(form)
            {
                case WeaponForm.Heavy:
                {
                    var spec=Player.HammerSpec;
                    int root=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Universal,HammerMastery.None),-1,"Гравимолот","Два встречных удара",
                        "ЛКМ — два чередующихся тяжёлых удара. ПКМ — особая атака после полного заряда.",HammerHue,null,
                        ()=>Player.TryAdminEquipHammer(HammerBranch.Universal,out adminMessage));
                    int boomerang=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.None),root,"Бумеранг","Заряженный бросок с возвратом",
                        "Молот летит по дуге и возвращается в руку. Ведёт к «Взрыву в полёте» или «Рикошету».",HammerHue,
                        ()=>Player.ChooseHammerBranch(HammerBranch.ChargedThrow),()=>Player.TryAdminEquipHammer(HammerBranch.ChargedThrow,out adminMessage));
                    int airburst=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Airburst),boomerang,"Взрыв в полёте","ПКМ в полёте — взрыв",
                        "Повторный ПКМ, пока молот летит, взрывает его и задевает врагов вокруг. Возврат к герою ускоряется.",HammerHue,
                        ()=>Player.ChooseHammerMastery(HammerMastery.Airburst),()=>Player.TryAdminEquipHammerMastery(HammerMastery.Airburst,out adminMessage));
                    int ricochet=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Ricochet),boomerang,"Рикошет ×4","До четырёх целей за бросок",
                        "Брошенный молот отскакивает от врага к врагу — до четырёх дополнительных целей.",HammerHue,
                        ()=>Player.ChooseHammerMastery(HammerMastery.Ricochet),()=>Player.TryAdminEquipHammerMastery(HammerMastery.Ricochet,out adminMessage));
                    int axe=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.None),root,"Топор","Больший размах, круговой удар",
                        "Широкие тяжёлые взмахи вокруг героя. Ведёт к «Вращению».",HammerHue,
                        ()=>Player.ChooseHammerBranch(HammerBranch.Axe),()=>Player.TryAdminEquipHammer(HammerBranch.Axe,out adminMessage));
                    int spin=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.Spin),axe,"Вращение","Держи ПКМ — вихрь ударов",
                        "Пока ПКМ зажата, топор вращается вокруг героя и бьёт всех рядом. Движение замедляется.",HammerHue,
                        ()=>Player.ChooseHammerMastery(HammerMastery.Spin),()=>Player.TryAdminEquipHammerMastery(HammerMastery.Spin,out adminMessage));
                    int vibration=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Vibration,HammerMastery.None),root,"Вибрация","Волна от попадания ЛКМ",
                        VibrationDetail(HammerMastery.None),new Color(.75f,.49f,1),
                        ()=>Player.ChooseHammerBranch(HammerBranch.Vibration),()=>Player.TryAdminEquipHammer(HammerBranch.Vibration,out adminMessage));
                    int irritation=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Vibration,HammerMastery.Irritation),vibration,"Раздражение","Накопи заряды и взорви их",
                        VibrationDetail(HammerMastery.Irritation),new Color(1,.38f,.34f),
                        ()=>Player.ChooseHammerMastery(HammerMastery.Irritation),()=>Player.TryAdminEquipHammerMastery(HammerMastery.Irritation,out adminMessage));
                    int carapace=TreeAdd(WeaponPortraits.Hammer(spec,HammerBranch.Vibration,HammerMastery.Carapace),vibration,"Панцирь","Попадание даёт щит",
                        VibrationDetail(HammerMastery.Carapace),new Color(.36f,.88f,.83f),
                        ()=>Player.ChooseHammerMastery(HammerMastery.Carapace),()=>Player.TryAdminEquipHammerMastery(HammerMastery.Carapace,out adminMessage));
                    if(carried)
                        current=Player.HammerTechnique.Value switch
                        {
                            HammerMastery.Airburst => airburst, HammerMastery.Ricochet => ricochet, HammerMastery.Spin => spin,
                            HammerMastery.Irritation => irritation, HammerMastery.Carapace => carapace,
                            _ when Player.HammerSpecialization.Value==HammerBranch.Vibration => vibration,
                            _ => Player.HammerSpecialization.Value==HammerBranch.ChargedThrow ? boomerang : Player.HammerSpecialization.Value==HammerBranch.Axe ? axe : root
                        };
                    break;
                }
                case WeaponForm.Sword:
                {
                    int parent=-1;
                    string[] captions={"Серия и выпад","Рывки сквозь врагов","Телепорт, затем Тень"};
                    string[] details={"Серия из трёх ударов. Удержи и отпусти ПКМ — выпад с отскоком.",
                        "Удерживай ПКМ — серия до трёх рывков. Каждый стоит 40 Потока и рассекает врагов на пути.",
                        "ПКМ — телепорт сквозь врагов. Через секунду Тень повторит твою серию ударов."};
                    for(int t=1;t<=3;t++)
                    {
                        int stage=t;
                        parent=TreeAdd(WeaponPortraits.Sword(Player.Blade,t),parent,StageName(AstralPlayer.SwordTierLabel(t)),captions[t-1],details[t-1],SwordHue,
                            t>1 ? new Action(Player.AdvanceSword) : null,()=>Player.TryAdminEquipSword(stage,out adminMessage));
                        if(carried && Player.HasSword && tier==t) current=parent;
                    }
                    break;
                }
                case WeaponForm.Bow:
                case WeaponForm.Firearm:
                {
                    // One line: the carbine is the third stage II choice of the bow.
                    int Bow(BowStage stage,int parent)
                    {
                        int node=TreeAdd(WeaponPortraits.Bow(stage),parent,BowRules.Name(stage),BowRules.Caption(stage),BowRules.Detail(stage),BowRules.Tint(stage),
                            parent<0 ? null : new Action(()=>Player.ChooseBowStage(stage)),()=>Player.TryAdminEquipBow(stage,out adminMessage));
                        if(Player.HasBow && Player.BowNode.Value==stage) current=node;
                        return node;
                    }
                    int root=Bow(BowStage.Star,-1);
                    int volley=Bow(BowStage.Volley,root);
                    int hail=Bow(BowStage.Hail,root);
                    foreach(var stage in BowLeaves) Bow(stage,BowRules.Parent(stage)==BowStage.Volley ? volley : hail);
                    int carbine=TreeAdd(WeaponPortraits.Firearm(FirearmModel.Carbine),root,"Карабин","Кометная метка",
                        FirearmDetail(2,FirearmTuning.None),FirearmRules.Tint(FirearmModel.Carbine),Player.ChooseCarbine,()=>Player.TryAdminEquipFirearm(2,FirearmTuning.None,out adminMessage));
                    if(Player.HasFirearm) current=carbine;
                    foreach(var tuning in new[]{FirearmTuning.Brace,FirearmTuning.Maneuver,FirearmTuning.Close})
                    {
                        var chosen=tuning;var model=FirearmRules.ModelFor(3,tuning);
                        int leaf=TreeAdd(WeaponPortraits.Firearm(model),carbine,FirearmRules.For(model).Name,FirearmRules.SpecialName(model),FirearmDetail(3,tuning),FirearmRules.Tint(model),
                            ()=>Player.ChooseFirearmTuning(chosen),()=>Player.TryAdminEquipFirearm(3,chosen,out adminMessage));
                        if(Player.HasFirearm && tier>=3 && Player.GunTuning.Value==tuning) current=leaf;
                    }
                    break;
                }
                case WeaponForm.Imprint:
                {
                    int AddSummon(ImprintKind node,int parent)
                    {
                        int index=TreeAdd(WeaponPortraits.Imprint(Player.ImprintSpec,node),parent,ImprintForms.Name(node),
                            ImprintForms.Caption(node),ImprintForms.Controls(node),ImprintHue,
                            parent<0 ? null : ()=>Player.ChooseImprint(node),()=>Player.TryAdminEquipImprint(node,out adminMessage));
                        if(carried && Player.ImprintNode.Value==node) current=index;
                        return index;
                    }
                    int root=AddSummon(ImprintKind.Familiar,-1);
                    foreach(var branch in ImprintBranches)
                    {
                        int parent=AddSummon(branch,root);
                        foreach(var leaf in ImprintChoices(branch)) AddSummon(leaf,parent);
                    }
                    break;
                }
                default:
                {
                    Color hue=WeaponHue(form);var weapon=Session.Catalog.Weapon(form);
                    int root=TreeAdd(null,-1,weapon ? weapon.DisplayName : "Оружие","Базовая форма",WeaponPitch(form),hue,null,null);
                    if(carried && tier<=1) current=root;
                    var techniques=new[]{
                        (WeaponTechnique.Strike,"Прямой удар","Опора на Gravis","Удары усиливаются от Gravis. Надёжный прямой урон."),
                        (WeaponTechnique.Focus,"Фокусировка","Опора на Lux","Удары усиливаются от Lux и Потока."),
                        (WeaponTechnique.Decay,"Распад","Lux, урон со временем","Удары оставляют на враге распад, который наносит урон со временем.")};
                    foreach(var (technique,name,caption,detail) in techniques)
                    {
                        var chosen=technique;
                        int branch=TreeAdd(null,root,name,caption,detail,hue,()=>Player.ChooseTechnique(chosen),null);
                        int leaf=TreeAdd(null,branch,name+" · пробуждение","Усиленная атака","ПКМ — усиленная атака за 24 Потока.",hue,Player.MasterWeapon,null);
                        if(carried && tier>=2 && Player.Technique.Value==technique) current=tier>=3 ? leaf : branch;
                    }
                    break;
                }
            }
            MarkWeaponTree(current);
            return current;
        }

        void MarkWeaponTree(int current)
        {
            foreach(var node in weaponTree) { node.Current=node.Taken=node.Available=node.Closed=false; }
            if(current<0) return;
            for(int at=current;at>=0;at=weaponTree[at].Parent) weaponTree[at].Taken=true;
            weaponTree[current].Current=true;
            for(int i=0;i<weaponTree.Count;i++)
            {
                var node=weaponTree[i];
                if(node.Taken) continue;
                // A node is still reachable when the current node is one of its ancestors.
                bool reachable=false;
                for(int at=node.Parent;at>=0;at=weaponTree[at].Parent) if(at==current) { reachable=true;break; }
                node.Closed=!reachable;
                node.Available=reachable && node.Parent==current;
            }
        }

        void EnsureTreeStyles()
        {
            if(treeName!=null) return;
            treeName=new GUIStyle(heading){fontSize=19,alignment=TextAnchor.UpperCenter,wordWrap=false,clipping=TextClipping.Overflow};
            treeCaption=new GUIStyle(small){fontSize=13,alignment=TextAnchor.UpperCenter,wordWrap=true,clipping=TextClipping.Clip};
            treeBadge=new GUIStyle(heading){fontSize=18,alignment=TextAnchor.MiddleCenter};
            treeState=new GUIStyle(small){fontSize=12,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
            treeDetailTitle=new GUIStyle(heading){fontSize=22,alignment=TextAnchor.UpperLeft};
            treeBadgeLarge=new GUIStyle(treeBadge){fontSize=40};
            treeStateLeft=new GUIStyle(treeState){alignment=TextAnchor.MiddleLeft};
            treeNameLeft=new GUIStyle(treeName){alignment=TextAnchor.UpperLeft,fontSize=17};
            treeCaptionLeft=new GUIStyle(treeCaption){alignment=TextAnchor.UpperLeft,fontSize=12};
            treeDetailBody=new GUIStyle(small){wordWrap=true};
        }

        // Tidy layout: leaves get equal slots left to right, parents sit over their children.
        void LayoutWeaponTree(Rect area,out float slot)
        {
            var children=new List<int>[weaponTree.Count];
            for(int i=0;i<weaponTree.Count;i++) children[i]=new List<int>();
            for(int i=0;i<weaponTree.Count;i++) if(weaponTree[i].Parent>=0) children[weaponTree[i].Parent].Add(i);
            int leaves=0;foreach(var c in children) if(c.Count==0) leaves++;
            float step=area.width/Mathf.Max(1,leaves);slot=step;
            float cursor=area.x;
            void Place(int i)
            {
                if(children[i].Count==0) { weaponTree[i].X=cursor+step*.5f;cursor+=step;return; }
                foreach(int c in children[i]) Place(c);
                weaponTree[i].X=(weaponTree[children[i][0]].X+weaponTree[children[i][children[i].Count-1]].X)*.5f;
            }
            for(int i=0;i<weaponTree.Count;i++) if(weaponTree[i].Parent<0) Place(i);
        }

        // Draws the tree inside area; returns the node clicked this frame (or -1).
        int DrawWeaponTree(Rect area,TreeMode mode,float appear,bool armed)
        {
            EnsureTreeStyles();
            if(weaponTree.Count==0) return -1;
            LayoutWeaponTree(area,out float slot);
            int depthCount=1;foreach(var n in weaponTree) depthCount=Mathf.Max(depthCount,n.Depth+1);
            float rowH=area.height/depthCount;
            bool compact=rowH<150;
            float nodeH=Mathf.Min(rowH-(compact ? 14 : 30),compact ? 100 : 200);
            float nodeW=Mathf.Min(slot-12,compact ? 262 : 290);
            // Wide trees (the bow line) have no room for text beside the picture.
            bool narrow=compact && nodeW<170;
            var rects=new Rect[weaponTree.Count];
            for(int i=0;i<weaponTree.Count;i++)
            {
                var n=weaponTree[i];
                float w=nodeW;
                // Lone chains (sword) get a comfortable width instead of the full slot.
                rects[i]=new Rect(n.X-w*.5f,area.y+n.Depth*rowH+(rowH-nodeH)*.5f,w,nodeH);
            }
            float time=Time.unscaledTime;
            float pulse=Gentle ? .5f : .5f+.5f*Mathf.Sin(time*3.1f);
            var before=GUI.color;
            // Connections first, under the cards.
            for(int i=0;i<weaponTree.Count;i++)
            {
                var n=weaponTree[i];if(n.Parent<0) continue;
                var p=rects[n.Parent];var c=rects[i];
                Vector2 a=new Vector2(p.center.x,p.yMax),b=new Vector2(c.center.x,c.y);
                float midY=(a.y+b.y)*.5f;
                Color line;float thickness;
                if(n.Taken) { line=WithAlpha(n.Hue,.95f*appear);thickness=3.5f; }
                else if(n.Available) { line=WithAlpha(Color.Lerp(n.Hue,Color.white,.25f*pulse),(.55f+.4f*pulse)*appear);thickness=3; }
                else if(n.Closed) { line=new Color(.4f,.38f,.5f,.25f*appear);thickness=1.5f; }
                else { line=WithAlpha(n.Hue,.45f*appear);thickness=2; }
                if(mode==TreeMode.Admin && !n.Taken) { line=WithAlpha(n.Hue,.55f*appear);thickness=2; }
                // Plain rectangles: rotated segments land elsewhere inside a GUI group (the F1 panel).
                float half=thickness*.5f;
                Fill(new Rect(a.x-half,a.y,thickness,midY-a.y),line);
                Fill(new Rect(Mathf.Min(a.x,b.x)-half,midY-half,Mathf.Abs(b.x-a.x)+thickness,thickness),line);
                Fill(new Rect(b.x-half,midY,thickness,b.y-midY),line);
                if(n.Available && !Gentle)
                {
                    // A spark travels down an available branch: "this is where you go next".
                    float t=Mathf.Repeat(time*.7f+i*.21f,1);
                    float len1=Mathf.Abs(midY-a.y),len2=Mathf.Abs(b.x-a.x),len3=Mathf.Abs(b.y-midY),total=len1+len2+len3,d=t*total;
                    Vector2 spark=d<len1 ? Vector2.Lerp(a,new Vector2(a.x,midY),d/Mathf.Max(1,len1)) :
                        d<len1+len2 ? Vector2.Lerp(new Vector2(a.x,midY),new Vector2(b.x,midY),(d-len1)/Mathf.Max(1,len2)) :
                        Vector2.Lerp(new Vector2(b.x,midY),b,(d-len1-len2)/Mathf.Max(1,len3));
                    HaloAt(spark,26,WithAlpha(Color.Lerp(n.Hue,Color.white,.5f),.8f*appear));
                }
            }
            int hover=-1,clicked=-1;
            for(int i=0;i<weaponTree.Count;i++)
            {
                var n=weaponTree[i];var r=rects[i];
                bool interactive=mode==TreeMode.Admin ? n.Equip!=null : n.Available && n.Pick!=null && armed;
                bool over=interactive && r.Contains(Event.current.mousePosition);
                if(r.Contains(Event.current.mousePosition)) hover=i;
                float lift=over ? 1 : 0;
                var shown=new Rect(r.x,r.y-lift*4,r.width,r.height);
                float alpha=(n.Closed && mode!=TreeMode.Admin ? .42f : 1)*appear;
                if(n.Available || n.Current) HaloAt(shown.center,Mathf.Max(shown.width,shown.height)*(1.25f+.12f*pulse),WithAlpha(n.Hue,(n.Current ? .22f : .16f+.14f*pulse)*appear));
                Fill(new Rect(shown.x+4,shown.y+6,shown.width,shown.height),new Color(0,0,0,.35f*alpha));
                Fill(shown,new Color(.035f,.026f,.068f,.97f*alpha));
                Fill(new Rect(shown.x,shown.y,shown.width,shown.height*.5f),WithAlpha(n.Hue,(n.Closed ? .02f : .06f+.06f*lift+(n.Current ? .05f : 0))*appear));
                GUI.color=before*new Color(1,1,1,alpha);
                if(narrow)
                {
                    GUI.Label(new Rect(shown.x+4,shown.y+1,30,22),Roman(n.Depth+1),treeBadge);
                    float artH=shown.height-44;
                    var pic=new Rect(shown.x+4,shown.y+3,shown.width-8,artH);
                    if(n.Picture) GUI.DrawTexture(pic,n.Picture,ScaleMode.ScaleToFit,true);
                    FitName(treeName,n.Name,shown.width-8,15);
                    GUI.Label(new Rect(shown.x+2,pic.yMax-2,shown.width-4,24),n.Name,treeName);
                    GUI.Label(new Rect(shown.x,shown.yMax-22,shown.width,20),TreeStateLabel(n,mode,over),treeState);
                }
                else if(compact)
                {
                    float art=shown.height-14;
                    var pic=new Rect(shown.x+6,shown.y+7,art*1.12f,art);
                    if(n.Picture) GUI.DrawTexture(pic,n.Picture,ScaleMode.ScaleToFit,true);
                    else GUI.Label(pic,Roman(n.Depth+1),treeBadge);
                    float tx=pic.xMax+6,tw=shown.xMax-tx-8;
                    GUI.Label(new Rect(shown.x+7,shown.y+3,34,24),Roman(n.Depth+1),treeBadge);
                    FitName(treeNameLeft,n.Name,tw,17);
                    GUI.Label(new Rect(tx,shown.y+3,tw,30),n.Name,treeNameLeft);
                    GUI.Label(new Rect(tx,shown.y+29,tw,shown.height-48),n.Caption,treeCaptionLeft);
                    GUI.Label(new Rect(tx,shown.yMax-23,tw,22),TreeStateLabel(n,mode,over),treeStateLeft);
                }
                else
                {
                    float picH=shown.height*.44f;
                    var pic=new Rect(shown.x+8,shown.y+8,shown.width-16,picH);
                    if(n.Picture) GUI.DrawTexture(pic,n.Picture,ScaleMode.ScaleToFit,true);
                    else GUI.Label(pic,Roman(n.Depth+1),treeBadgeLarge);
                    GUI.Label(new Rect(shown.x+8,shown.y+6,40,26),Roman(n.Depth+1),treeBadge);
                    FitName(treeName,n.Name,shown.width-20,19);
                    GUI.Label(new Rect(shown.x+10,pic.yMax+1,shown.width-20,32),n.Name,treeName);
                    var cap=GUI.color;GUI.color=cap*WithAlpha(Color.Lerp(n.Hue,Color.white,.45f),1);
                    GUI.Label(new Rect(shown.x+10,pic.yMax+31,shown.width-20,shown.height-picH-62),n.Caption,treeCaption);
                    GUI.color=cap;
                    GUI.Label(new Rect(shown.x+8,shown.yMax-25,shown.width-16,22),TreeStateLabel(n,mode,over),treeState);
                }
                GUI.color=before;
                float outline=n.Current ? 2.5f : over ? 2 : n.Available ? 1.5f : 1;
                Color edge=n.Current ? WithAlpha(Color.Lerp(n.Hue,Color.white,.35f),appear) : n.Available ? WithAlpha(n.Hue,(.55f+.4f*pulse)*appear) :
                    n.Taken ? WithAlpha(n.Hue,.7f*appear) : WithAlpha(n.Hue,(n.Closed ? .15f : .35f)*appear);
                Outline(shown,edge,outline);
                if(interactive && appear>.6f && GUI.Button(r,GUIContent.none,GUIStyle.none)) clicked=i;
            }
            if(Event.current.type==EventType.Repaint) treeHover=hover;
            GUI.color=before;
            return clicked;
        }

        // F1: the full tree, every node equips its stage at once; the strip below explains it.
        void AdminWeaponTree(WeaponForm form,Rect area,bool withDetail=true)
        {
            BuildWeaponTree(form);
            float detail=withDetail ? Mathf.Min(98,area.height*.3f) : -8;
            int clicked=DrawWeaponTree(new Rect(area.x,area.y,area.width,area.height-detail-8),TreeMode.Admin,1,true);
            if(withDetail) DrawWeaponTreeDetail(new Rect(area.x,area.yMax-detail,area.width,detail),1);
            if(clicked>=0) weaponTree[clicked].Equip?.Invoke();
        }

        // Long names shrink to one line instead of losing their end.
        static void FitName(GUIStyle style,string name,float width,int size)
        {
            style.fontSize=size;var content=new GUIContent(name);
            while(style.fontSize>11 && style.CalcSize(content).x>width) style.fontSize--;
        }
        static string TreeStateLabel(WeaponTreeNode n,TreeMode mode,bool over)
        {
            if(n.Current) return "● Сейчас";
            if(n.Taken && mode!=TreeMode.Admin) return "Пройдено";
            if(mode==TreeMode.Admin) return "Экипировать";
            if(n.Available) return over ? "Нажми, чтобы выбрать" : "Можно выбрать";
            return n.Closed ? "Закрыто" : "Откроется позже";
        }

        // The detail strip under a tree: the hovered node, else the first available, else current.
        void DrawWeaponTreeDetail(Rect rect,float appear)
        {
            if(weaponTree.Count==0) return;
            int focus=treeHover;
            if(focus<0) focus=weaponTree.FindIndex(n=>n.Available);
            if(focus<0) focus=weaponTree.FindIndex(n=>n.Current);
            if(focus<0) focus=0;
            var n=weaponTree[focus];
            Fill(rect,new Color(.03f,.022f,.06f,.9f*appear));
            Fill(new Rect(rect.x,rect.y,3,rect.height),WithAlpha(n.Hue,.9f*appear));
            var before=GUI.color;GUI.color=before*new Color(1,1,1,appear);
            GUI.Label(new Rect(rect.x+16,rect.y+4,rect.width-32,36),Roman(n.Depth+1)+" · "+n.Name,treeDetailTitle);
            // Where a branch leads: name its stage III.
            string leads="";
            var next=new List<string>();
            for(int i=0;i<weaponTree.Count;i++) if(weaponTree[i].Parent==focus) next.Add(weaponTree[i].Name);
            if(next.Count>0) leads="  →  дальше: "+string.Join(" / ",next);
            GUI.Label(new Rect(rect.x+16,rect.y+40,rect.width-32,rect.height-46),n.Detail+leads,treeDetailBody);
            GUI.color=before;
        }
    }
}
