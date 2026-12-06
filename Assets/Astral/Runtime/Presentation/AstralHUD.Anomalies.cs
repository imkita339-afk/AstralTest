using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The three anomalies on screen: three health bars side by side in a fixed order, with the phases' marks, the
    // outline of a bar standing on its mark, who is open and who is guarded (and the thread between them), what is
    // happening now and the last line of the fight.
    public sealed partial class AstralHUD
    {
        GUIStyle anomalyName,anomalyTag,anomalyCue,anomalyLine,anomalyOrder;
        readonly AstralEnemy[] anomalies=new AstralEnemy[3];
        float anomalyAlpha;

        // Their own attacks, in the order they matter to the hero.
        static bool ActCue(in AnomalyState s,double now,ulong hero,out string cue,out Color color)
        {
            color=new Color(.78f,.6f,1f);cue=null;
            switch(AnomalyActs.Order(s.WatcherAct,hero))
            {
                case AnomalyAct.Still: cue="Глаза откроются · стой на месте";break;
                case AnomalyAct.Run: cue="Глаза откроются · не останавливайся";color=new Color(1,.5f,.7f);break;
                case AnomalyAct.Away: cue="Глаза откроются · повернись к Intuetur спиной";color=new Color(.84f,.95f,1f);break;
                case AnomalyAct.Eclipse: cue="Затмение · спрячься в тени Delin или Vorat";color=new Color(1,.8f,.5f);break;
                case AnomalyAct.Copies: cue="Тёмные копии бьют по очереди · уйди с линии";break;
            }
            if(cue!=null) return true;
            color=new Color(.55f,.88f,1f);
            switch(s.MawAct.Kind)
            {
                case AnomalyAct.Pull: cue="Vorat затягивает · беги от пасти";break;
                case AnomalyAct.Dive: cue=now<s.MawAct.At ? "Vorat под полом · уйди от тени" : "Волна · перепрыгни";break;
                case AnomalyAct.Shower: cue="Звёзды падают под ноги · не останавливайся и не возвращайся";break;
                case AnomalyAct.Bond:
                    var bond=s.MawAct;bool tied=bond.Prey==hero || bond.Other==hero;
                    if(now<bond.At) cue=bond.Other!=0 ? tied ? "Звёздная нить · бегите друг к другу" : "Звёздная нить связала двоих" : tied ? "Звёздная нить · добеги до звезды" : "Звёздная нить на другом герое";
                    if(tied) color=new Color(1,.8f,.5f);
                    break;
                case AnomalyAct.Breath: cue="Звёздный выдох · встань вплотную к Vorat или за спину";break;
            }
            if(cue!=null) return true;
            color=new Color(1,.96f,.88f);
            switch(s.BentAct.Kind)
            {
                case AnomalyAct.Wave: cue="Delin шлёт разрезы · уходи в сторону";break;
                case AnomalyAct.Cage: cue="Клетка сжимается · выйди через просвет";break;
                case AnomalyAct.Halves: cue=now<s.BentAct.At ? "Delin рассекает площадку · уйди с закрашенной половины" : "Теперь другая половина · перейди черту";break;
                case AnomalyAct.Dial: cue="Черта идёт по кругу · перепрыгни";break;
                case AnomalyAct.Storm: cue="Буря разрезов · выйди из круга";break;
            }
            return cue!=null;
        }

        static void AnomalyCue(in AnomalyState s,double now,ulong hero,out string cue,out Color color)
        {
            if(ActCue(s,now,hero,out cue,out color)) return;
            cue=null;color=new Color(.8f,.82f,1f);
            bool mine=s.Hero==hero || s.Hero2==hero,pair=s.Hero2!=0;
            switch(s.Mode)
            {
                case AnomalyMode.Skirmish:
                    if(s.Lines>0) { cue="Глаза вспыхнули · уйди с узкой линии";color=new Color(.72f,.74f,1f); }
                    else if(s.Lunge!=0) { cue="Выпад Vorat · уйди с полосы";color=new Color(.55f,.88f,1f); }
                    else cue="Они прикрывают друг друга";
                    break;
                case AnomalyMode.Carve: cue=s.SlamAt>0 ? "Delin чертит шов · отойди от белой полосы" : "Delin идёт к проходу";color=new Color(1,.96f,.88f);break;
                case AnomalyMode.Ignite:
                    bool hunted=s.AimAt>0 && (s.Aim==hero || s.Aim2==hero),both=s.Aim2!=0;
                    cue=!s.Dark ? "Шов горит" : s.Lines>0 ? "Линия выпущена · уйди с неё" : hunted ? both ? s.Seams==1 ? "Intuetur целится в двоих · проведите обе линии через тёмный шов" : "Intuetur целится в двоих · каждому свой шов" : "Intuetur целится в тебя · проведи линию через тёмный шов" :
                        s.AimAt>0 ? "Intuetur целится в другого героя" : "Шов тёмный · его зажжёт линия Intuetur";
                    if(s.Dark) cue+=" · залпов: "+(s.Volleys+(s.Lines>0 ? 1 : 0))+(s.CoolAt>0 ? " · горящий гаснет через "+Mathf.Max(0,Mathf.CeilToInt((float)(s.CoolAt-now))) : "");
                    color=hunted ? new Color(1,.8f,.5f) : new Color(.74f,.76f,1f);break;
                case AnomalyMode.Mark:
                    cue=s.Phase==1 ? "Intuetur ставит двойника за швом" : mine && pair ? (s.Phase==4 ? "Кольцо между вами · заведите его за оба шва от Vorat" : "Кольцо между вами · заведите его за шов от Vorat") : mine ? (s.Phase==4 ? "Кольцо на тебе · встань за оба шва от Vorat" : "Кольцо на тебе · встань за шов от Vorat") : pair ? "Кольцо ведут двое других" : "Кольцо ведёт другого героя";
                    color=mine && s.Phase>1 ? new Color(1,.8f,.5f) : new Color(.74f,.76f,1f);break;
                case AnomalyMode.Charge: cue=now>=s.RushAt ? "РЫВОК" : s.Turned!=0 ? "Vorat бежит обратно · уйди с широкой полосы" : "Двойник стоит · уйди с широкой полосы";color=new Color(.55f,.9f,1f);break;
                case AnomalyMode.Rest: cue="Vorat без сил · открыты горло Vorat и Intuetur";color=new Color(1,.84f,.6f);break;
                case AnomalyMode.Open: cue="ВСЕ ТРОЕ ОТКРЫТЫ · они отбиваются";color=new Color(1,.86f,.5f);break;
                case AnomalyMode.Turn: cue="Защита меняется";break;
                case AnomalyMode.Finale: cue="Связь рвётся";color=new Color(1,.86f,.5f);break;
            }
            if(s.Phase==AnomalyRules.Phases && s.Floors==7 && s.Mode==AnomalyMode.Skirmish) { cue="Последний рывок через оба шва оборвёт связь";color=new Color(1,.8f,.45f); }
        }

        // True while the anomalies own the bottom of the screen.
        bool DrawAnomalyHud()
        {
            var lead=AstralEnemy.AnomalyLead;
            bool near=lead && Vector3.Distance(Player.transform.position,lead.transform.position)<60;
            anomalyAlpha=Mathf.MoveTowards(anomalyAlpha,near && !boardOpen && InventoryDepth<=0 ? 1 : 0,Time.unscaledDeltaTime*(near ? 1.6f : 2.5f));
            if(!lead) return false;
            PrepareBossStyles();
            if(near && introducedBoss!=lead.NetworkObjectId)
            { introducedBoss=lead.NetworkObjectId;introAt=Time.unscaledTime;BossName="Творцы";BossTitle="Delin · Intuetur · Vorat";karaxBoss=true; }
            DrawBossIntro();
            float a=anomalyAlpha;
            if(a<=.01f) return true;
            if(anomalyName==null)
            {
                anomalyName=new GUIStyle(heading){fontSize=21,alignment=TextAnchor.LowerLeft,wordWrap=false};
                anomalyTag=new GUIStyle(small){fontSize=13,alignment=TextAnchor.UpperCenter,fontStyle=FontStyle.Bold,wordWrap=false};
                anomalyCue=new GUIStyle(small){fontSize=17,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,wordWrap=false};
                anomalyLine=new GUIStyle(anomalyCue){fontSize=16};
                foreach(var style in new[]{anomalyName,anomalyTag,anomalyCue,anomalyLine}) style.normal.textColor=Color.white;
            }
            var s=lead.Anomaly.Value;double now=lead.ServerNow;
            for(int i=0;i<3;i++) anomalies[i]=AstralEnemy.AnomalyOf((AnomalyKind)i);
            float gap=26,total=Mathf.Min(860,width*.52f),w=Mathf.Round((total-gap*2)/3),left=Mathf.Round(width*.5f-total*.5f),y=Mathf.Round(height-60);
            int bare=AnomalyArena.Bare(s);
            for(int i=0;i<3;i++)
                if(anomalies[i]) DrawAnomalyBar(anomalies[i],s,i,new Rect(left+i*(w+gap),y,w,14),(bare&(1<<i))!=0,a);
            if(s.Linked!=0) DrawAnomalyThread(s,left,y-9,w,gap,a);
            AnomalyCue(s,now,Player.NetworkObjectId,out var cue,out var color);
            var old=GUI.color;
            if(cue!=null)
            {
                var r=new Rect(width*.5f-400,y-68,800,26);
                GUI.color=new Color(0,0,0,.6f*a);GUI.Label(new Rect(r.x+1,r.y+2,r.width,r.height),cue,anomalyCue);
                color.a=a;GUI.color=color;GUI.Label(r,cue,anomalyCue);GUI.color=old;
            }
            // The looks and the eclipse are a word each: there is no time to read more.
            var look=s.WatcherAct;var order=AnomalyActs.Order(look,Player.NetworkObjectId);
            if(AnomalyActs.Looks(order) || order==AnomalyAct.Eclipse)
            {
                bool run=order==AnomalyAct.Run;float f=Mathf.Clamp01(AnomalyActs.Warned(look,now)*5)*a,beat=1+(Gentle ? 0 : .06f*Mathf.Sin(Time.unscaledTime*(run ? 18 : 5)));
                string word=run ? "БЕГИ" : order==AnomalyAct.Still ? "ЗАМРИ" : order==AnomalyAct.Away ? "ОТВЕРНИСЬ" : "В ТЕНЬ";
                Color tone=run ? new Color(1,.5f,.7f,f) : order==AnomalyAct.Still ? new Color(.8f,.68f,1f,f) : order==AnomalyAct.Away ? new Color(.84f,.95f,1f,f) : new Color(1,.8f,.5f,f);
                anomalyOrder??=new GUIStyle(anomalyCue){fontSize=58};
                var r=new Rect(width*.5f-300,Mathf.Max(height*.24f,294)-45,600,90);var matrix=GUI.matrix;
                GUI.matrix=matrix*Matrix4x4.TRS(r.center,Quaternion.identity,new Vector3(beat,beat,1))*Matrix4x4.Translate(-r.center);
                GUI.color=new Color(0,0,0,.7f*f);GUI.Label(new Rect(r.x+2,r.y+3,r.width,r.height),word,anomalyOrder);
                GUI.color=tone;GUI.Label(r,word,anomalyOrder);
                GUI.matrix=matrix;GUI.color=old;
            }
            float age=Time.unscaledTime-AnomalyFeed.At;
            if(AnomalyFeed.Line!=null && age<4.2f)
            {
                float f=Mathf.Clamp01(age/.2f)*Mathf.Clamp01((4.2f-age)/.6f)*a;var c=AnomalyFeed.Color;
                Fill(new Rect(width*.5f-330,206,660,34),new Color(.018f,.013f,.045f,.7f*f));
                GUI.color=new Color(Mathf.Lerp(c.r,1,.3f),Mathf.Lerp(c.g,1,.3f),Mathf.Lerp(c.b,1,.3f),f);
                LabelShadow(new Rect(width*.5f-330,207,660,32),AnomalyFeed.Line,anomalyLine);GUI.color=old;
            }
            return true;
        }

        void DrawAnomalyBar(AstralEnemy enemy,in AnomalyState s,int i,Rect inner,bool bare,float a)
        {
            DrawIrritationStacks(enemy,inner.xMax-24,inner.y-34,a);
            float now=Time.unscaledTime,pulse=Gentle ? .6f : .5f+.5f*Mathf.Sin(now*6);
            float cap=Mathf.Max(1,Mathf.Max(enemy.HealthCap.Value,enemy.Health.Value));
            var state=DamageFeed.Bar(enemy,enemy.Health.Value/cap,now,Time.unscaledDeltaTime);
            bool guarded=s.Linked!=0 && (s.GuardMask&(1<<i))!=0,floor=(s.Floors&(1<<i))!=0;
            Color tint=AnomalyArena.Colors[i],gold=new Color(1,.8f,.42f),shield=new Color(.45f,.62f,1f);
            var old=GUI.color;var white=Texture2D.whiteTexture;
            var name=new Rect(inner.x+2,inner.y-34,inner.width,28);
            GUI.color=new Color(0,0,0,.6f*a);GUI.Label(new Rect(name.x+1,name.y+2,name.width,name.height),AnomalyArena.Names[i],anomalyName);
            GUI.color=new Color(tint.r,tint.g,tint.b,a);GUI.Label(name,AnomalyArena.Names[i],anomalyName);
            // Open, guarded or standing on the mark: the word, the outline and the colour say it together.
            string tag=floor ? "НА ОТМЕТКЕ" : guarded ? "ЗАЩИЩЁН −80%" : bare ? "ОТКРЫТ" : null;
            if(tag!=null)
            {
                Color c=floor ? new Color(.92f,.92f,1f) : guarded ? shield : gold;
                GUI.color=new Color(0,0,0,.6f*a);GUI.Label(new Rect(inner.x+1,inner.yMax+9,inner.width,22),tag,anomalyTag);
                GUI.color=new Color(c.r,c.g,c.b,a);GUI.Label(new Rect(inner.x,inner.yMax+8,inner.width,22),tag,anomalyTag);
            }
            GUI.color=old;
            var shell=new Rect(inner.x-3,inner.y-3,inner.width+6,inner.height+6);
            Rounded(new Rect(shell.x-1,shell.y+2,shell.width+2,shell.height+2),white,new Color(0,0,0,.45f*a),shell.height*.5f);
            Rounded(shell,white,new Color(.02f,.018f,.035f,.93f*a),shell.height*.5f);
            Color rim=floor ? Color.Lerp(new Color(.75f,.78f,.95f),Color.white,pulse) : guarded ? shield : bare ? Color.Lerp(gold,Color.white,pulse*.4f) : new Color(tint.r*.6f,tint.g*.6f,tint.b*.6f);
            Rounded(floor ? new Rect(shell.x-2,shell.y-2,shell.width+4,shell.height+4) : shell,white,new Color(rim.r,rim.g,rim.b,(floor || bare || guarded ? .95f : .7f)*a),shell.height*.5f,floor ? 2.5f : 1.5f);
            float ratio=Mathf.Clamp01(state.Shown);
            var trail=inner;trail.width=Mathf.Round(inner.width*Mathf.Clamp01(state.Trail));
            Rounded(trail,white,new Color(1,.92f,.78f,.7f*a),inner.height*.5f);
            var fill=inner;fill.width=Mathf.Round(inner.width*ratio);
            if(fill.width>=1)
            {
                Color body=guarded ? Color.Lerp(tint,new Color(.3f,.36f,.6f),.65f) : s.Mode==AnomalyMode.Finale ? Color.Lerp(tint,Color.white,pulse) : Color.Lerp(tint,new Color(.3f,.28f,.45f),.22f);
                Rounded(fill,white,new Color(body.r,body.g,body.b,a),inner.height*.5f);
                Rounded(new Rect(fill.x+1,fill.y+1,Mathf.Max(0,fill.width-2),inner.height*.38f),white,new Color(1,1,1,.25f*a),inner.height*.2f);
                float hit=Mathf.Exp(-(now-state.HitAt)*7);
                if(hit>.02f) Rounded(fill,white,new Color(1,1,1,.5f*hit*a),inner.height*.5f);
            }
            for(int q=1;q<=AnomalyRules.Phases;q++)
            {
                float x=Mathf.Round(inner.x+inner.width*AnomalyRules.Floor(q));
                bool spent=s.Phase>q,next=s.Phase==q;
                Fill(new Rect(x-1,inner.y-(next ? 5 : 2),2,inner.height+(next ? 10 : 4)),spent ? new Color(.5f,.48f,.6f,.5f*a) : new Color(1,.93f,.72f,(next ? 1 : .6f)*a));
            }
        }

        // The borrowed guard: a taut line over the bars from the healthiest to the most wounded.
        void DrawAnomalyThread(in AnomalyState s,float left,float y,float w,float gap,float a)
        {
            int from=-1,to=-1;
            for(int i=0;i<3;i++) { if((s.OpenMask&(1<<i))!=0 && from<0) from=i;if((s.GuardMask&(1<<i))!=0 && to<0) to=i; }
            if(from<0 || to<0) return;
            float x0=left+from*(w+gap)+w*.5f,x1=left+to*(w+gap)+w*.5f,run=Time.unscaledTime*.9f%1;
            Fill(new Rect(Mathf.Min(x0,x1),y,Mathf.Abs(x1-x0),2),new Color(1,.74f,.42f,.75f*a));
            for(int k=0;k<3;k++) Glow(new Vector2(Mathf.Lerp(x0,x1,Gentle ? k*.5f : (run+k/3f)%1),y+1),12,new Color(1,.82f,.5f,.9f*a));
        }
    }
}
