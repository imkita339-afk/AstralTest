using System.Collections.Generic;
using System.Globalization;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // World-anchored combat feedback (damage numbers, enemy health) and the run's damage report.
    public sealed partial class AstralHUD
    {
        GUIStyle damageStyle,barName,bossName,chartLabel,chartValue,statValue,statLabel;
        GUIStyle irritationCount;
        static readonly string[] ChargeCounts={"","×1","×2","×3","×4","×5"};
        Texture2D enemyFill,chartWash;
        static readonly NumberFormatInfo Grouped=new NumberFormatInfo{NumberGroupSeparator=" ",NumberDecimalSeparator=","};
        static readonly Color Starlight=new Color(1,.95f,.86f), Amber=new Color(1,.77f,.43f), Mint=new Color(.45f,.95f,.82f),
            LuxViolet=new Color(.82f,.65f,1), KillGold=new Color(1,.87f,.52f), Rim=new Color(.78f,.6f,1);
        const int OverlayWorldMask=~(1<<2);

        static string Amount(float value)
        {
            if(value<=0) return "0";
            if(value<1) return Mathf.Max(.1f,value).ToString("0.#",Grouped);
            return Mathf.RoundToInt(value).ToString("#,0",Grouped);
        }
        static float OutCubic(float t) { t=1-Mathf.Clamp01(t);return 1-t*t*t; }
        static float InQuad(float t) { t=Mathf.Clamp01(t);return t*t; }

        void SetupCombatStyles()
        {
            if(damageStyle!=null) return;
            damageStyle=new GUIStyle(GUI.skin.label){font=body.font,fontSize=33,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false,clipping=TextClipping.Overflow};
            damageStyle.normal.textColor=Color.white;
            barName=new GUIStyle(small){fontSize=13,alignment=TextAnchor.LowerCenter,wordWrap=false,clipping=TextClipping.Overflow};
            bossName=new GUIStyle(heading){fontSize=18,alignment=TextAnchor.LowerCenter,wordWrap=false,clipping=TextClipping.Overflow};
            chartLabel=new GUIStyle(small){fontSize=13,wordWrap=false,clipping=TextClipping.Overflow};
            chartValue=new GUIStyle(body){fontSize=16,wordWrap=false,clipping=TextClipping.Overflow};
            statValue=new GUIStyle(heading){fontSize=30,wordWrap=false,clipping=TextClipping.Overflow};
            statLabel=new GUIStyle(small){fontSize=14,wordWrap=false,clipping=TextClipping.Overflow};
            // A warm danger gradient, brightest along the top edge like lit gas.
            enemyFill=new Texture2D(1,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave};
            for(int y=0;y<32;y++)
            {
                float v=y/31f;
                Color c=v>.55f ? Color.Lerp(new Color(1,.36f,.27f),new Color(1,.70f,.56f),(v-.55f)/.45f) : Color.Lerp(new Color(.66f,.12f,.22f),new Color(1,.36f,.27f),v/.55f);
                enemyFill.SetPixel(0,y,c);
            }
            enemyFill.Apply();
            // Chart area: opaque under the line, clear at the baseline.
            chartWash=new Texture2D(1,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave};
            for(int y=0;y<64;y++) { float v=y/63f;chartWash.SetPixel(0,y,new Color(1,1,1,v*v)); }
            chartWash.Apply();
        }
        void DisposeCombatOverlay() { if(enemyFill) Destroy(enemyFill);if(chartWash) Destroy(chartWash); }

        static void Rounded(Rect r,Texture texture,Color color,float radius,float border=0)
        {
            if(r.width<=0 || r.height<=0 || color.a<=0) return;
            GUI.DrawTexture(r,texture,ScaleMode.StretchToFill,true,0,color,border,Mathf.Min(radius,Mathf.Min(r.width,r.height)*.5f));
        }

        // Drawn on Repaint only: nothing here takes input.
        void DrawCombatOverlay()
        {
            if(Event.current.type!=EventType.Repaint) return;
            var cam=Camera.main;
            if(!cam || !RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) return;
            SetupCombatStyles();
            float now=Time.unscaledTime;
            if(ShowEnemyHealth) DrawEnemyBars(cam,now);
            if(ShowDamageNumbers) DrawDamageNumbers(cam,now);
            else DamageFeed.Prune(now);
        }

        // Player preferences from Settings → Game (applied by AstralMenu). Statistics are still recorded while hidden.
        internal static bool ShowEnemyHealth=true,ShowDamageNumbers=true;

        void DrawEnemyBars(Camera cam,float now)
        {
            float dt=Time.unscaledDeltaTime;
            Vector3 eye=cam.transform.position;
            foreach(var enemy in AstralEnemy.Live)
            {
                if(!enemy || !enemy.IsSpawned || enemy.DeathPresented || enemy.Spawning || enemy.Health.Value<=0 || enemy.DrillHidden) continue;
                if(enemy.IsCibarius || enemy.IsKarax || enemy.IsAnomaly) continue;   // his bar runs along the bottom (AstralHUD.Boss)
                bool boss=enemy.Boss.Value;
                float size=enemy.Spec.BodySize*(boss ? 1.5f : 1);
                Vector3 top=enemy.CombatCenter+Vector3.up*(size*.5f+.42f);
                float distance=Vector3.Distance(eye,top);
                if(distance>34) continue;
                var screen=cam.WorldToScreenPoint(top);
                if(screen.z<.2f || Physics.Linecast(eye,enemy.CombatCenter,OverlayWorldMask,QueryTriggerInteraction.Ignore)) continue;
                float cap=Mathf.Max(1,Mathf.Max(enemy.HealthCap.Value,enemy.Health.Value));
                var state=DamageFeed.Bar(enemy,enemy.Health.Value/cap,now,dt);
                Vector2 p=new Vector2(screen.x/scale,(Screen.height-screen.y)/scale);

                float k=boss ? 1 : Mathf.Clamp(12/distance,.72f,1.1f);
                bool warden=enemy.Spec.Role==EnemyRole.Warden;
                float w=Mathf.Round((boss ? 220 : warden ? 88 : 70)*k),h=Mathf.Round(Mathf.Max(5,(boss ? 12 : warden ? 8 : 7)*k));
                float hit=Mathf.Exp(-(now-state.HitAt)*7);
                float ratio=Mathf.Clamp01(state.Shown);
                bool idle=ratio>.995f && hit<.05f;
                float alpha=(1-Mathf.InverseLerp(26,34,distance))*(idle ? .5f : 1);
                if(alpha<=.01f) continue;

                var inner=new Rect(Mathf.Round(p.x-w*.5f),Mathf.Round(p.y-h*.5f),w,h);
                float shake=Gentle ? 0 : hit*1.4f*Mathf.Sin(now*90);
                inner.x+=shake;
                var shell=new Rect(inner.x-2,inner.y-2,inner.width+4,inner.height+4);
                var white=Texture2D.whiteTexture;
                float r=h*.5f;
                // Below a quarter of health the bar warms and breathes, so a near kill reads at a glance.
                float low=ratio<.3f ? 1-ratio/.3f : 0;
                float pulse=low>0 && !Gentle ? .5f+.5f*Mathf.Sin(now*9) : 0;
                Color rim=boss ? new Color(1,.82f,.48f,.85f) : warden ? new Color(.62f,.82f,1,.7f) : new Color(Rim.r,Rim.g,Rim.b,.32f+.4f*hit);

                // Soft drop shadow, dark glass shell and its thin rim.
                Rounded(new Rect(shell.x-1,shell.y+1,shell.width+2,shell.height+2),white,new Color(0,0,0,.35f*alpha),shell.height*.5f+1);
                Rounded(shell,white,new Color(.025f,.016f,.05f,.88f*alpha),shell.height*.5f);
                Rounded(shell,white,new Color(rim.r,rim.g,rim.b,rim.a*alpha),shell.height*.5f,1);
                // Track with a faint inner shade along the top edge.
                Rounded(inner,white,new Color(.11f,.05f,.13f,.96f*alpha),r);
                Rounded(new Rect(inner.x,inner.y,inner.width,Mathf.Max(1,h*.35f)),white,new Color(0,0,0,.25f*alpha),r);
                // Chip trail: the recently lost share, pale and fading as it drains.
                var trail=inner;trail.width=Mathf.Round(inner.width*Mathf.Clamp01(state.Trail));
                float chip=Mathf.Clamp01((state.Trail-ratio)*6);
                Rounded(trail,white,new Color(1,.86f,.72f,(.55f+.35f*chip)*alpha),r);
                // Live fill, its glossy highlight and the hit flash.
                var fill=inner;fill.width=Mathf.Round(inner.width*ratio);
                if(fill.width>=1)
                {
                    Color tint=Color.Lerp(Color.white,new Color(1.15f,.82f,.6f),low*(.6f+.4f*pulse));
                    Rounded(fill,enemyFill,new Color(tint.r,tint.g,tint.b,alpha),r);
                    var gloss=new Rect(fill.x+1,fill.y+1,Mathf.Max(0,fill.width-2),Mathf.Max(1,h*.38f));
                    Rounded(gloss,white,new Color(1,1,1,.22f*alpha),gloss.height*.5f);
                    if(hit>.02f) Rounded(fill,white,new Color(1,1,1,.6f*hit*alpha),r);
                }
                // Quarter marks (tenths for a boss) make damage readable as a fraction.
                int marks=boss ? 10 : 4;
                for(int i=1;i<marks;i++)
                {
                    float mx=Mathf.Round(inner.x+inner.width*i/marks);
                    bool major=!boss || i==5;
                    Fill(new Rect(mx,inner.y+(major ? 0 : h*.3f),1,major ? h : h*.7f),new Color(.02f,.01f,.04f,(major ? .55f : .35f)*alpha));
                }
                if(ratio>.01f && ratio<.995f)
                    Glow(new Vector2(fill.xMax,inner.center.y),h*2.8f,new Color(1,.82f,.68f,(.4f+.45f*hit)*alpha));

                var before=GUI.color;GUI.color=new Color(1,1,1,alpha);
                if(boss)
                {
                    LabelShadow(new Rect(p.x-200,shell.y-30,400,26),enemy.Spec.DisplayName,bossName);
                    var percent=new GUIStyle(chartLabel){alignment=TextAnchor.MiddleLeft};
                    LabelShadow(new Rect(shell.xMax+8,shell.center.y-10,80,20),Mathf.CeilToInt(ratio*100)+"%",percent);
                }
                else if(distance<11) LabelShadow(new Rect(p.x-120,shell.y-19,240,17),enemy.Spec.DisplayName,barName);
                if(enemy.TrainingTarget.Value) LabelShadow(new Rect(shell.xMax+6,shell.center.y-10,120,20),enemy.Health.Value.ToString(CombatDamage.DisplayFormat)+" HP",chartLabel);
                GUI.color=before;
                // Damage values rise through the middle. Keep the charge visible beside the bar during a hit.
                float badgeX=shell.xMin>=56 ? shell.xMin-29 : shell.xMax+29;
                DrawIrritationStacks(enemy,badgeX,shell.center.y-12,alpha);
            }
            if(Time.frameCount%30==0) DamageFeed.ForgetMissingBars();
        }

        void DrawIrritationStacks(AstralEnemy enemy,float x,float y,float alpha)
        {
            if(!Player || !Player.HasVibrationHammer || Player.HammerTechnique.Value!=HammerMastery.Irritation) return;
            int stacks=Player.IrritationStacks(enemy.NetworkObjectId);
            if(stacks==0) return;
            var icon=WeaponSwingVfx.IrritationIcon;
            if(irritationCount==null)
            {
                irritationCount=new GUIStyle(body){fontSize=16,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,
                    padding=new RectOffset(0,0,0,0),wordWrap=false};
                irritationCount.normal.textColor=Color.white;
            }
            bool full=stacks==AstralPlayer.MaxIrritation;
            var badge=new Rect(Mathf.Round(x-25),Mathf.Round(y),50,24);
            var old=GUI.color;GUI.color=Color.white;
            Rounded(badge,Texture2D.whiteTexture,new Color(.084f,.027f,.08f,.92f*alpha),6);
            Rounded(badge,Texture2D.whiteTexture,full ? new Color(1,.73f,.32f,.92f*alpha) : new Color(.85f,.40f,.38f,.50f*alpha),6,1);
            GUI.color=new Color(1,1,1,alpha);
            if(icon) GUI.DrawTexture(new Rect(badge.x+2,badge.y,24,24),icon,ScaleMode.ScaleToFit,true);
            GUI.color=full ? new Color(1,.87f,.56f,alpha) : new Color(1,.94f,.87f,alpha);
            LabelShadow(new Rect(badge.x+24,badge.y-1,24,25),ChargeCounts[Mathf.Min(stacks,AstralPlayer.MaxIrritation)],irritationCount);
            GUI.color=old;
        }

        void DrawDamageNumbers(Camera cam,float now)
        {
            DamageFeed.Prune(now);
            var matrix=GUI.matrix;var before=GUI.color;
            foreach(var n in DamageFeed.Numbers)
            {
                var screen=cam.WorldToScreenPoint(n.World);
                if(screen.z<.2f) continue;
                float age=now-n.Born,life=DamageFeed.Lifetime(n),t=age/life;
                float side=n.Seed*2-1;
                Vector2 p=new Vector2(screen.x/scale,(Screen.height-screen.y)/scale);
                // A short pop, then a rising arc that leans to one side and settles back slightly.
                float rise=Gentle ? 26*t : 62*OutCubic(t*1.1f)-14*t*t;
                float drift=Gentle ? 0 : side*(12+24*OutCubic(t));
                p+=new Vector2(side*10+drift,-rise-Mathf.Min(n.Stack,4)*26);
                float pop=1;
                if(!Gentle) pop=age<.08f ? Mathf.Lerp(.3f,1.3f,OutCubic(age/.08f)) : 1+.3f*Mathf.Exp(-(age-.08f)*14)*Mathf.Cos((age-.08f)*24);
                float bump=Gentle || n.Bumped<=n.Born+.001f ? 0 : .3f*Mathf.Exp(-(now-n.Bumped)*16);
                float fade=t<.6f ? 1 : 1-InQuad((t-.6f)/.4f);
                float size=Mathf.Lerp(.78f,1.22f,Mathf.Clamp01(Mathf.Log10(Mathf.Max(1,n.Amount))/3))*(1+n.Weight*.4f);
                if(n.Lethal) size*=1.25f;
                if(!n.Own) size*=.72f;
                if(n.Guarded) size*=.86f;
                size*=Mathf.Clamp(11/Mathf.Max(.1f,screen.z),.62f,1.12f)*Mathf.Lerp(1,.84f,Mathf.Clamp01((t-.6f)/.4f));
                float s=size*(pop+bump),alpha=fade*(n.Own ? 1 : .55f);
                if(alpha<=.01f || s<=.05f) continue;

                Color tone=n.Lethal ? KillGold : n.Guarded ? new Color(.66f,.78f,.84f) : n.Source.Move==DamageMove.Decay ? LuxViolet :
                    n.Source.Origin==DamageOrigin.Item ? Color.Lerp(n.Source.ItemTint,Color.white,.45f) : Starlight;
                Color glow=n.Lethal ? KillGold : n.Source.Origin==DamageOrigin.Item ? n.Source.ItemTint : n.Source.Move==DamageMove.Decay ? LuxViolet : Amber;

                GUI.matrix=matrix;
                // Starlight behind the digits: a soft halo, a brief spark on contact, rays for a kill.
                GUI.color=new Color(glow.r,glow.g,glow.b,(n.Lethal ? .42f : .2f)*alpha);
                float halo=(n.Lethal ? 96 : 62)*s;
                GUI.DrawTexture(new Rect(p.x-halo*.5f,p.y-halo*.32f,halo,halo*.64f),art.Halo);
                if(!Gentle && age<.2f)
                {
                    float spark=1-age/.2f,r=54*s*(.6f+.4f*spark);
                    GUI.color=new Color(1,1,1,.7f*spark*alpha);
                    GUI.DrawTexture(new Rect(p.x-r*.5f,p.y-r*.5f,r,r),art.Star);
                }
                if(n.Lethal && !Gentle)
                {
                    float r=118*s;
                    GUIUtility.RotateAroundPivot(age*40+n.Seed*90,p);
                    GUI.color=new Color(glow.r,glow.g,glow.b,.6f*alpha);
                    GUI.DrawTexture(new Rect(p.x-r*.5f,p.y-r*.5f,r,r),art.Spikes);
                    GUI.matrix=matrix;
                }
                GUIUtility.ScaleAroundPivot(new Vector2(s,s),p);
                string text=Amount(n.Amount);
                var rect=new Rect(p.x-130,p.y-28,260,56);
                GUI.color=new Color(0,0,0,.4f*alpha);
                GUI.Label(new Rect(rect.x,rect.y+3,rect.width,rect.height),text,damageStyle);
                GUI.color=new Color(.03f,.012f,.07f,.92f*alpha);
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI*.25f;
                    GUI.Label(new Rect(rect.x+Mathf.Cos(a)*1.7f,rect.y+Mathf.Sin(a)*1.7f,rect.width,rect.height),text,damageStyle);
                }
                GUI.color=new Color(tone.r,tone.g,tone.b,alpha);
                GUI.Label(rect,text,damageStyle);
            }
            GUI.matrix=matrix;GUI.color=before;
        }

        // ── End of run ───────────────────────────────────────────────────────────
        struct BreakdownRow { public string Label,Detail;public float Value;public Color Color; }

        void DrawEnd(bool won)
        {
            SetupCombatStyles();
            RunDamageLog.Sync();
            var run=RunDirector.Instance;
            bool slice=run.Phase.Value==RunPhase.SliceComplete;
            var panelRect=new Rect(width*.5f-590,height*.5f-404,1180,808);
            art.DrawPanel(panelRect,Color.white);
            Fill(new Rect(panelRect.x+26,panelRect.y+24,panelRect.width-52,panelRect.height-48),new Color(.02f,.03f,.055f,.9f));
            float x=panelRect.x+56,w=panelRect.width-112,y=panelRect.y+44;
            Text(x,y,w,40,slice ? "Нижний ярус пройден" : won ? "Поле сохранено" : "Поток угас",heading);
            Text(x,y+42,w,46,slice ? "Доступный участок башни завершён. Поиски Астры продолжатся выше." :
                won ? "Экспедиция завершена. Новые формы оружия открываются после 1 и 2 побед." :
                "Экспедиция завершена. Попробуй изменить связи звёзд или выбрать другую форму оружия.",small);

            float duration=RunDamageLog.Duration;
            y+=98;
            string best=RunDamageLog.Best>0 ? (RunDamageLog.BestSource.Origin==DamageOrigin.Weapon ? RunDamageLog.BestSource.UpgradeLabel+" · "+RunDamageLog.BestSource.MoveLabel : RunDamageLog.BestSource.UpgradeLabel) : "—";
            StatTile(new Rect(x,y,300,70),"Урон за забег",Amount(RunDamageLog.Total),null,true);
            StatTile(new Rect(x+320,y,180,70),"Урон в секунду",Amount(RunDamageLog.Total/duration),null);
            StatTile(new Rect(x+520,y,260,70),"Лучший удар",RunDamageLog.Best>0 ? Amount(RunDamageLog.Best) : "—",best);
            StatTile(new Rect(x+800,y,120,70),"Добито",RunDamageLog.Kills.ToString(),null);
            StatTile(new Rect(x+940,y,128,70),"Время",Clock(duration),null);

            y+=92;
            DrawTimelineCard(new Rect(x,y,w,236),duration);
            y+=256;
            float half=(w-24)*.5f;
            DrawBreakdownCard(new Rect(x,y,half,226),"Урон предметов","Предметы не нанесли урона в этом забеге.",ItemRows());
            DrawBreakdownCard(new Rect(x+half+24,y,half,226),"Урон оружия по прокачкам","Оружие не нанесло урона в этом забеге.",WeaponRows());
            if(Click(new Rect(panelRect.center.x-200,panelRect.yMax-84,400,52),"Вернуться к началу",true)) Session.Leave();
        }
        static string Clock(float seconds)
        {
            int total=Mathf.Max(0,Mathf.RoundToInt(seconds));
            return total>=3600 ? (total/3600)+":"+(total/60%60).ToString("00")+":"+(total%60).ToString("00") : (total/60)+":"+(total%60).ToString("00");
        }
        void StatTile(Rect r,string label,string value,string detail,bool hero=false)
        {
            GUI.Label(new Rect(r.x,r.y,r.width,20),label,statLabel);
            var style=statValue;int size=style.fontSize;style.fontSize=hero ? 40 : 30;
            LabelShadow(new Rect(r.x,r.y+18,r.width,hero ? 50 : 40),value,style);
            style.fontSize=size;
            if(detail!=null) GUI.Label(new Rect(r.x,r.y+56,r.width+40,20),detail,statLabel);
        }

        void Card(Rect card)
        {
            var white=Texture2D.whiteTexture;
            Rounded(card,white,new Color(.035f,.03f,.075f,.88f),14);
            Rounded(card,white,new Color(Rim.r,Rim.g,Rim.b,.16f),14,1);
        }
        void DrawTimelineCard(Rect card,float duration)
        {
            Card(card);
            var series=RunDamageLog.PerSecond;
            int seconds=Mathf.Max(1,Mathf.CeilToInt(duration));
            int bucket=Mathf.Max(1,Mathf.CeilToInt(seconds/90f));
            int count=Mathf.Max(2,Mathf.CeilToInt(seconds/(float)bucket));
            var values=new float[count];
            for(int i=0;i<series.Count;i++) values[Mathf.Min(count-1,i/bucket)]+=series[i];
            for(int i=0;i<count;i++) values[i]/=bucket;
            if(count>4)
            {
                var smooth=new float[count];
                for(int i=0;i<count;i++) smooth[i]=(values[Mathf.Max(0,i-1)]+values[i]*2+values[Mathf.Min(count-1,i+1)])*.25f;
                values=smooth;
            }
            float peak=0;int peakAt=0;
            for(int i=0;i<count;i++) if(values[i]>peak) { peak=values[i];peakAt=i; }

            GUI.Label(new Rect(card.x+20,card.y+12,500,24),"Урон за забег",chartValue);
            GUI.Label(new Rect(card.x+20,card.y+34,600,20),bucket==1 ? "урон в секунду" : "урон в секунду, среднее за "+bucket+" с",chartLabel);
            var plot=new Rect(card.x+66,card.y+64,card.width-96,card.height-100);
            if(RunDamageLog.Total<=0)
            {
                GUI.Label(new Rect(plot.x,plot.center.y-12,plot.width,24),"Урон не нанесён.",centered);
                return;
            }
            float top=NiceCeiling(peak);
            var white=Texture2D.whiteTexture;
            var grid=new Color(.5f,.44f,.66f,.22f);
            var tickRight=new GUIStyle(chartLabel){alignment=TextAnchor.MiddleRight};
            for(int i=0;i<=4;i++)
            {
                float gy=Mathf.Round(plot.yMax-plot.height*i*.25f);
                // Solid baseline, dashed guides above it.
                if(i==0) Fill(new Rect(plot.x,gy,plot.width,1),new Color(grid.r,grid.g,grid.b,.5f));
                else DashH(plot.x,plot.xMax,gy,grid);
                if(i%2==0) GUI.Label(new Rect(plot.x-64,gy-10,56,20),Amount(top*i*.25f),tickRight);
            }
            for(int i=0;i<=4;i++)
            {
                float gx=plot.x+plot.width*i*.25f;
                var tick=new GUIStyle(chartLabel){alignment=i==0 ? TextAnchor.UpperLeft : i==4 ? TextAnchor.UpperRight : TextAnchor.UpperCenter};
                float lx=i==0 ? gx : i==4 ? gx-80 : gx-40;
                GUI.Label(new Rect(lx,plot.yMax+8,80,18),Clock(duration*i*.25f),tick);
            }
            foreach(var floor in RunDamageLog.Floors)
            {
                float fx=Mathf.Round(plot.x+plot.width*Mathf.Clamp01(floor.At/duration));
                DashV(fx,plot.y+16,plot.yMax,new Color(Rim.r,Rim.g,Rim.b,.38f));
                var tagRect=new Rect(fx-30,plot.y-4,60,18);
                Rounded(tagRect,white,new Color(Rim.r,Rim.g,Rim.b,.16f),9);
                GUI.Label(tagRect,"этаж "+floor.Floor,new GUIStyle(chartLabel){alignment=TextAnchor.MiddleCenter,fontSize=12});
            }

            Vector2 Point(int i) => new Vector2(plot.x+plot.width*i/(count-1f),plot.yMax-plot.height*Mathf.Clamp01(values[i]/top));
            float step=plot.width/(count-1f);
            // A Catmull-Rom curve through the samples, clamped to the plot so it never dips below zero.
            const int Sub=6;
            var curve=new Vector2[(count-1)*Sub+1];
            for(int i=0;i<count-1;i++)
            {
                Vector2 p0=Point(Mathf.Max(0,i-1)),p1=Point(i),p2=Point(i+1),p3=Point(Mathf.Min(count-1,i+2));
                for(int s=0;s<Sub;s++)
                {
                    float t=s/(float)Sub,t2=t*t,t3=t2*t;
                    var c=.5f*(2*p1+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t2+(-p0+3*p1-3*p2+p3)*t3);
                    c.y=Mathf.Clamp(c.y,plot.y,plot.yMax);
                    curve[i*Sub+s]=c;
                }
            }
            curve[curve.Length-1]=Point(count-1);
            float CurveY(float x)
            {
                float f=Mathf.Clamp01((x-plot.x)/plot.width)*(curve.Length-1);
                int i=Mathf.Min(curve.Length-2,(int)f);
                return Mathf.Lerp(curve[i].y,curve[i+1].y,f-i);
            }
            // The wash fades from the line down to the baseline, in thin slices so it has no steps.
            for(float sx=plot.x;sx<plot.xMax;sx+=2)
            {
                float wash=CurveY(sx+1);
                float depth=plot.yMax-wash;
                if(depth<1) continue;
                GUI.DrawTexture(new Rect(sx,wash,Mathf.Min(2,plot.xMax-sx),depth),chartWash,ScaleMode.StretchToFill,true,0,
                    new Color(Mint.r,Mint.g,Mint.b,.06f+.16f*(depth/plot.height)),0,0);
            }
            // Average damage per second as a quiet reference line.
            float average=RunDamageLog.Total/Mathf.Max(1,duration);
            if(average>0 && average<top)
            {
                float ay=Mathf.Round(plot.yMax-plot.height*average/top);
                DashH(plot.x,plot.xMax,ay,new Color(Amber.r,Amber.g,Amber.b,.55f),6,4);
                GUI.Label(new Rect(plot.x+6,ay-19,160,18),"среднее "+Amount(average)+"/с",new GUIStyle(chartLabel){alignment=TextAnchor.LowerLeft,normal={textColor=Amber}});
            }
            // Soft glow under a crisp line.
            for(int i=0;i<curve.Length-1;i++) Segment(curve[i],curve[i+1],new Color(Mint.r,Mint.g,Mint.b,.14f),7);
            for(int i=0;i<curve.Length-1;i++) Segment(curve[i],curve[i+1],Mint,2.4f);
            Dot(Point(count-1),Mint);
            // Direct label on the peak only.
            var peakPoint=Point(peakAt);
            Glow(peakPoint,34,new Color(Mint.r,Mint.g,Mint.b,.55f));
            Dot(peakPoint,Mint);
            string peakText="пик "+Amount(peak)+"/с";
            var peakRect=new Rect(Mathf.Clamp(peakPoint.x-55,plot.x,plot.xMax-110),Mathf.Max(card.y+48,peakPoint.y-30),110,20);
            Rounded(peakRect,white,new Color(.02f,.06f,.06f,.85f),10);
            Rounded(peakRect,white,new Color(Mint.r,Mint.g,Mint.b,.5f),10,1);
            GUI.Label(peakRect,peakText,new GUIStyle(chartLabel){alignment=TextAnchor.MiddleCenter,normal={textColor=ink}});

            var mouse=Event.current.mousePosition;
            if(new Rect(plot.x-8,plot.y-8,plot.width+16,plot.height+16).Contains(mouse))
            {
                int i=Mathf.Clamp(Mathf.RoundToInt((mouse.x-plot.x)/step),0,count-1);
                var at=Point(i);
                DashV(at.x,plot.y,plot.yMax,new Color(ink.r,ink.g,ink.b,.4f));
                Glow(at,28,new Color(Mint.r,Mint.g,Mint.b,.5f));
                Dot(at,Mint);
                string tip=Clock(i*bucket)+(bucket>1 ? "–"+Clock(Mathf.Min(seconds,(i+1)*bucket)) : "")+" · "+Amount(values[i])+" урона/с";
                var tipRect=new Rect(Mathf.Clamp(at.x+14,plot.x,plot.xMax-230),Mathf.Clamp(at.y-46,card.y+6,plot.yMax-36),230,32);
                Rounded(new Rect(tipRect.x,tipRect.y+2,tipRect.width,tipRect.height),white,new Color(0,0,0,.4f),8);
                Rounded(tipRect,white,new Color(.02f,.015f,.05f,.97f),8);
                Rounded(tipRect,white,new Color(Rim.r,Rim.g,Rim.b,.5f),8,1);
                GUI.Label(new Rect(tipRect.x+12,tipRect.y+6,tipRect.width-24,20),tip,new GUIStyle(chartLabel){normal={textColor=ink}});
            }
        }
        static void DashH(float x0,float x1,float y,Color color,float dash=4,float gap=4)
        {
            for(float x=x0;x<x1;x+=dash+gap) Fill(new Rect(x,y,Mathf.Min(dash,x1-x),1),color);
        }
        static void DashV(float x,float y0,float y1,Color color,float dash=4,float gap=4)
        {
            for(float y=y0;y<y1;y+=dash+gap) Fill(new Rect(x,y,1,Mathf.Min(dash,y1-y)),color);
        }
        void Dot(Vector2 at,Color color)
        {
            var white=Texture2D.whiteTexture;
            Rounded(new Rect(at.x-7,at.y-7,14,14),white,new Color(.035f,.03f,.075f,1),7);
            Rounded(new Rect(at.x-4.5f,at.y-4.5f,9,9),white,color,4.5f);
            Rounded(new Rect(at.x-2,at.y-3,3,3),white,new Color(1,1,1,.6f),1.5f);
        }
        static float NiceCeiling(float value)
        {
            if(value<=0) return 1;
            float magnitude=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(value)));
            foreach(float m in new[]{1f,1.5f,2f,2.5f,3f,4f,5f,6f,8f,10f}) if(m*magnitude>=value) return m*magnitude;
            return 10*magnitude;
        }

        List<BreakdownRow> ItemRows()
        {
            var rows=new List<BreakdownRow>();
            var items=new List<RunDamageLog.Line>(RunDamageLog.Items);
            items.Sort((a,b)=>b.Total.CompareTo(a.Total));
            float rest=RunDamageLog.Other;int folded=0;
            for(int i=0;i<items.Count;i++)
            {
                if(i>=4) { rest+=items[i].Total;folded++;continue; }
                var tint=items[i].Key.ItemTint;tint=Color.Lerp(tint,Color.white,.12f);tint.a=1;
                rows.Add(new BreakdownRow{Label=items[i].Key.ItemName,Value=items[i].Total,Color=tint,
                    Detail=items[i].Hits+" "+Hits(items[i].Hits)+" · лучший "+Amount(items[i].Best)});
            }
            if(rest>0) rows.Add(new BreakdownRow{Label=folded>0 ? "Остальное ("+folded+")" : "Прочее",Value=rest,Color=new Color(.55f,.55f,.6f),Detail=null});
            return rows;
        }
        List<BreakdownRow> WeaponRows()
        {
            // In the order the upgrades were used: the run's weapon progression reads top to bottom.
            var rows=new List<BreakdownRow>();
            foreach(var line in RunDamageLog.Weapons)
            {
                var moves=new List<(DamageMove Move,float Total)>(line.Moves);
                moves.Sort((a,b)=>b.Total.CompareTo(a.Total));
                var parts=new List<string>();
                for(int i=0;i<moves.Count && i<3;i++)
                {
                    var key=line.Key;key.Move=moves[i].Move;
                    parts.Add(key.MoveLabel+" "+Amount(moves[i].Total));
                }
                rows.Add(new BreakdownRow{Label=line.Key.UpgradeLabel,Value=line.Total,Color=Amber,Detail=string.Join(" · ",parts)});
            }
            return rows;
        }
        static string Hits(int n)
        {
            int m10=n%10,m100=n%100;
            return m10==1 && m100!=11 ? "удар" : m10>=2 && m10<=4 && (m100<12 || m100>14) ? "удара" : "ударов";
        }

        void DrawBreakdownCard(Rect card,string title,string empty,List<BreakdownRow> rows)
        {
            Card(card);
            GUI.Label(new Rect(card.x+20,card.y+12,card.width-40,24),title,chartValue);
            if(rows.Count==0) { GUI.Label(new Rect(card.x+20,card.y+48,card.width-40,40),empty,small);return; }
            float max=0;foreach(var r in rows) max=Mathf.Max(max,r.Value);
            float total=Mathf.Max(1,RunDamageLog.Total);
            float rowHeight=Mathf.Min(62,(card.height-52)/rows.Count);
            float y=card.y+46;
            var right=new GUIStyle(chartValue){alignment=TextAnchor.UpperRight};
            var mouse=Event.current.mousePosition;
            foreach(var row in rows)
            {
                float x=card.x+20,w=card.width-40;
                var dotRect=new Rect(x,y+6,9,9);
                Rounded(dotRect,Texture2D.whiteTexture,row.Color,4.5f);
                GUI.Label(new Rect(x+16,y,w-170,22),row.Label,chartValue);
                GUI.Label(new Rect(x+w-170,y,170,22),Amount(row.Value)+" · "+Mathf.RoundToInt(row.Value/total*100)+"%",right);
                var track=new Rect(x,y+25,w,10);
                Rounded(track,Texture2D.whiteTexture,new Color(.16f,.13f,.24f,.7f),4);
                float length=Mathf.Max(6,w*row.Value/Mathf.Max(1,max));
                // Square at the baseline, a 4px rounded data end.
                Rounded(new Rect(track.x,track.y,length,track.height),Texture2D.whiteTexture,row.Color,4);
                Fill(new Rect(track.x,track.y,Mathf.Min(4,length),track.height),row.Color);
                if(row.Detail!=null && rowHeight>=48) GUI.Label(new Rect(x,y+36,w,18),row.Detail,chartLabel);
                if(new Rect(x,y,w,rowHeight).Contains(mouse) && row.Detail!=null && rowHeight<48)
                    GUI.Label(new Rect(x,y+36,w,18),row.Detail,chartLabel);
                y+=rowHeight;
            }
        }
    }
}
