using UnityEngine;

namespace Astral
{
    // Cibarius on screen: a large health bar along the bottom with his name and title, and the entrance title
    // that announces him when the hero walks into his arena.
    public sealed partial class AstralHUD
    {
        const string CibariusName="Cibarius",CibariusTitle="Бог Хвори",KaraxName="Karax",KaraxTitle="Пожиратель орбит";
        string BossName="Cibarius",BossTitle="Бог Хвори";
        bool karaxBoss;
        GUIStyle bossNameStyle,bossTitle,bossState,introName,introTitle;
        float bossBarAlpha;
        ulong introducedBoss=ulong.MaxValue;
        float introAt=-100;

        static AstralEnemy CurrentCibarius()
        {
            foreach(var enemy in AstralEnemy.Live)
                if(enemy && enemy.IsSpawned && (enemy.IsCibarius || enemy.IsKarax) && !enemy.DeathPresented && enemy.Health.Value>0) return enemy;
            return null;
        }

        void PrepareBossStyles()
        {
            if(bossNameStyle!=null) return;
            bossNameStyle=new GUIStyle(heading){fontSize=30,alignment=TextAnchor.LowerLeft,wordWrap=false};
            bossTitle=new GUIStyle(small){fontSize=17,alignment=TextAnchor.UpperLeft,fontStyle=FontStyle.Italic,wordWrap=false};
            bossState=new GUIStyle(small){fontSize=16,alignment=TextAnchor.LowerRight,fontStyle=FontStyle.Bold,wordWrap=false};
            introName=new GUIStyle(heading){fontSize=72,alignment=TextAnchor.MiddleCenter,wordWrap=false};
            introTitle=new GUIStyle(heading){fontSize=26,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Italic,wordWrap=false};
        }

        void DrawBossHud()
        {
            if(Event.current.type!=EventType.Repaint || !Player) return;
            if(DrawAnomalyHud()) return;
            var boss=CurrentCibarius();
            if(boss)
            {
                karaxBoss=boss.IsKarax;
                BossName=karaxBoss ? KaraxName : CibariusName;BossTitle=karaxBoss ? KaraxTitle : CibariusTitle;
            }
            bool near=boss && Vector3.Distance(Player.transform.position,boss.transform.position)<(boss.IsKarax ? 60 : 48);
            if(boss && boss.IsKarax) DrawKaraxHud(boss);
            if(near && introducedBoss!=boss.NetworkObjectId) { introducedBoss=boss.NetworkObjectId;introAt=Time.unscaledTime; }
            bossBarAlpha=Mathf.MoveTowards(bossBarAlpha,near && !boardOpen && InventoryDepth<=0 ? 1 : 0,Time.unscaledDeltaTime*(near ? 1.6f : 2.5f));
            PrepareBossStyles();
            DrawBossIntro();
            if(bossBarAlpha<=.01f || !boss) return;
            DrawBossBar(boss);
        }

        void DrawBossBar(AstralEnemy boss)
        {
            float now=Time.unscaledTime,a=bossBarAlpha;
            var s=boss.Cibarius.Value;
            var k=boss.Karax.Value;
            float cap=Mathf.Max(1,Mathf.Max(boss.HealthCap.Value,boss.Health.Value));
            var state=DamageFeed.Bar(boss,boss.Health.Value/cap,now,Time.unscaledDeltaTime);
            float ratio=Mathf.Clamp01(state.Shown);
            float w=Mathf.Min(820,width*.56f),h=16;
            var inner=new Rect(Mathf.Round(width*.5f-w*.5f),Mathf.Round(height-74),w,h);
            bool raging=!karaxBoss && s.Rage!=0;
            bool stunned=karaxBoss ? k.Mode==KaraxMode.Exposed : s.Mode==CibariusMode.Sag || s.Mode==CibariusMode.Window;
            float pulse=Gentle ? .5f : .5f+.5f*Mathf.Sin(now*7);
            var old=GUI.color;

            // Name, and his title right under it.
            var nameRect=new Rect(inner.x,inner.y-62,w,36);
            GUI.color=new Color(0,0,0,.6f*a);GUI.Label(new Rect(nameRect.x+2,nameRect.y+2,nameRect.width,nameRect.height),BossName,bossNameStyle);
            GUI.color=karaxBoss ? new Color(.88f,.82f,1f,a) : new Color(.86f,.95f,.72f,a);GUI.Label(nameRect,BossName,bossNameStyle);
            var titleRect=new Rect(inner.x+2,inner.y-27,w,22);
            GUI.color=new Color(0,0,0,.55f*a);GUI.Label(new Rect(titleRect.x+1,titleRect.y+1,titleRect.width,titleRect.height),BossTitle,bossTitle);
            GUI.color=new Color(.7f,.62f,.86f,.95f*a);GUI.Label(titleRect,BossTitle,bossTitle);
            // What he is doing, on the right: the cue the fight hangs on.
            string cue=null;Color cueColor=Color.white;
            if(karaxBoss) KaraxCue(boss,k,out cue,out cueColor);
            else if(stunned) { cue="ОГЛУШЁН · бей колокол";cueColor=new Color(1,.85f,.45f); }
            else if(s.Mode==CibariusMode.Ring || s.Mode==CibariusMode.Rest) { cue="Встань на отражатель, к которому он топает";cueColor=new Color(.85f,.95f,.7f); }
            else if(s.Mode==CibariusMode.Gather) { cue="Возвращается в центр";cueColor=new Color(.78f,.72f,.95f); }
            else if(raging) { cue="ЯРОСТЬ";cueColor=new Color(1,.35f,.3f); }
            if(cue!=null)
            {
                cueColor.a=a*(raging && !stunned ? .65f+.35f*pulse : 1);
                GUI.color=new Color(0,0,0,.5f*a);GUI.Label(new Rect(inner.x+1,inner.y-29,w,24),cue,bossState);
                GUI.color=cueColor;GUI.Label(new Rect(inner.x,inner.y-30,w,24),cue,bossState);
            }
            GUI.color=old;

            var white=Texture2D.whiteTexture;
            var shell=new Rect(inner.x-3,inner.y-3,inner.width+6,inner.height+6);
            Color rim=raging ? Color.Lerp(new Color(1,.3f,.25f),new Color(1,.6f,.4f),pulse) : stunned ? new Color(1,.85f,.45f) : karaxBoss ? new Color(.66f,.55f,1f) : new Color(.72f,.86f,.5f);
            Rounded(new Rect(shell.x-1,shell.y+2,shell.width+2,shell.height+2),white,new Color(0,0,0,.45f*a),shell.height*.5f);
            Rounded(shell,white,new Color(.02f,.015f,.04f,.92f*a),shell.height*.5f);
            Rounded(shell,white,new Color(rim.r,rim.g,rim.b,.85f*a),shell.height*.5f,1.5f);
            Rounded(inner,white,new Color(.09f,.05f,.11f,.96f*a),h*.5f);
            var trail=inner;trail.width=Mathf.Round(inner.width*Mathf.Clamp01(state.Trail));
            Rounded(trail,white,new Color(1,.92f,.78f,.7f*a),h*.5f);
            var fill=inner;fill.width=Mathf.Round(inner.width*ratio);
            if(fill.width>=1)
            {
                // Blight: a sickly green fading into violet; red-hot while enraged, gold while stunned.
                Color left=raging ? new Color(1,.28f,.22f) : stunned ? new Color(1,.78f,.35f) : karaxBoss ? new Color(.35f,.42f,.95f) : new Color(.55f,.78f,.3f);
                Color right=raging ? new Color(1,.55f,.3f) : stunned ? new Color(1,.92f,.6f) : karaxBoss ? new Color(.82f,.45f,1f) : new Color(.62f,.4f,.82f);
                int bands=24;
                for(int i=0;i<bands;i++)
                {
                    float u0=i/(float)bands,u1=(i+1)/(float)bands;
                    if(u0*inner.width>=fill.width) break;
                    var band=new Rect(inner.x+u0*inner.width,inner.y,Mathf.Min(u1*inner.width,fill.width)-u0*inner.width,h);
                    Color c=Color.Lerp(left,right,u0);c.a=a;
                    GUI.color=old*c;GUI.DrawTexture(band,white);
                }
                GUI.color=old;
                Rounded(new Rect(fill.x+1,fill.y+1,Mathf.Max(0,fill.width-2),h*.38f),white,new Color(1,1,1,.2f*a),h*.2f);
                float hit=Mathf.Exp(-(now-state.HitAt)*7);
                if(hit>.02f) Rounded(fill,white,new Color(1,1,1,.5f*hit*a),h*.5f);
            }
            // The quarters where he goes back to his ring puzzle; spent ones fade.
            for(int q=1;q<=CibariusArena.Puzzles;q++)
            {
                float u=CibariusArena.Threshold(q);
                float x=Mathf.Round(inner.x+inner.width*u);
                bool spent=karaxBoss ? k.Phase>q : s.Phase>q;
                Color mark=spent ? new Color(.5f,.45f,.6f,.5f*a) : new Color(1,.9f,.6f,.95f*a);
                Fill(new Rect(x-1,inner.y-5,2,h+10),mark);
                var diamond=new Rect(x-5,inner.y-11,10,10);
                var keep=GUI.matrix;GUIUtility.RotateAroundPivot(45,diamond.center);
                Fill(diamond,mark);GUI.matrix=keep;
            }
        }

        // Entering his arena: the screen darkens at the edges and his name rises out of it.
        void DrawBossIntro()
        {
            float age=Time.unscaledTime-introAt;
            const float length=5.2f;
            if(age<0 || age>length || boardOpen || InventoryDepth>0) return;
            float fadeIn=Mathf.SmoothStep(0,1,age/.9f),fadeOut=Mathf.SmoothStep(0,1,(length-age)/1.3f);
            float a=fadeIn*fadeOut;
            var old=GUI.color;
            // Letterbox bands slide in.
            float band=Mathf.Round(height*.11f*Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.7f))*fadeOut);
            Fill(new Rect(0,0,width,band),new Color(0,0,0,.85f));
            Fill(new Rect(0,height-band,width,band),new Color(0,0,0,.85f));
            // A dark veil behind the title.
            float cy=height*.36f;
            Fill(new Rect(0,cy-90,width,180),new Color(.01f,.005f,.02f,.45f*a));
            // The name, spaced out, settling from a slight scale-down; the title under it.
            float spread=Mathf.Lerp(.6f,1,Mathf.SmoothStep(0,1,age/2.4f));
            string spaced=string.Join(new string(' ',Mathf.Max(1,Mathf.RoundToInt(3*spread))),BossName.ToUpperInvariant().ToCharArray());
            var nameRect=new Rect(0,cy-58,width,84);
            GUI.color=karaxBoss ? new Color(.45f,.3f,.9f,.35f*a) : new Color(.35f,.6f,.2f,.35f*a);
            for(int i=0;i<4;i++) { float o=2+i*1.5f;GUI.Label(new Rect(nameRect.x+Mathf.Cos(i*1.6f)*o,nameRect.y+Mathf.Sin(i*1.6f)*o,nameRect.width,nameRect.height),spaced,introName); }
            GUI.color=new Color(0,0,0,.7f*a);GUI.Label(new Rect(nameRect.x+3,nameRect.y+4,nameRect.width,nameRect.height),spaced,introName);
            GUI.color=AstralEnemy.AnomalyLead ? new Color(.93f,.9f,1f,a) : new Color(.9f,.97f,.78f,a);GUI.Label(nameRect,spaced,introName);
            float lineHalf=Mathf.Lerp(30,300,Mathf.SmoothStep(0,1,Mathf.Clamp01((age-.4f)/1.4f)));
            Fill(new Rect(width*.5f-lineHalf,cy+30,lineHalf*2,2),karaxBoss ? new Color(.7f,.55f,1f,.7f*a) : new Color(.66f,.9f,.38f,.7f*a));
            float titleA=Mathf.SmoothStep(0,1,Mathf.Clamp01((age-.9f)/.8f))*fadeOut;
            GUI.color=new Color(0,0,0,.6f*titleA);GUI.Label(new Rect(2,cy+40,width,40),BossTitle,introTitle);
            GUI.color=new Color(.75f,.66f,.92f,titleA);GUI.Label(new Rect(0,cy+38,width,40),BossTitle,introTitle);
            GUI.color=old;
        }
    }
}
