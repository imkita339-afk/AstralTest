#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Every attack of Karax, first ignored (it must strike), then answered the way it asks (nobody may be hurt); then a
    // hero of ordinary speed and jump finds his own way through every combination of every phase.
    internal sealed partial class KaraxVerification
    {
        int hurt;float lost;
        void Hurt(float before,float after) { if(after<before-.01f && before>0) { hurt++;lost+=before-after; } }
        KaraxStrike Strike(KaraxAct act) { foreach(var k in boss.KaraxStrikeList) if(k.Kind==act) return k;return default; }
        static Vector3 Side(Vector3 d) => Vector3.Cross(Vector3.up,d);
        Vector3 Inward => (S.Center-boss.transform.position).normalized;
        void Frame(KaraxAct act,in KaraxStrike k)
        {
            var cam=Camera.main.transform;Vector3 b=boss.transform.position,d=S.Center-b;d.y=0;d=d.normalized;
            bool wide=act==KaraxAct.Wave || act==KaraxAct.Eclipse || act==KaraxAct.Hand || act==KaraxAct.Ring || act==KaraxAct.Well || act==KaraxAct.Devour;
            Vector3 at=wide ? b+d*9 : k.To-d*1.5f,from=at+d*(wide ? 18 : 13)+Side(d)*(wide ? 6 : 8);
            cam.position=SectorWorld.Instance.SurfacePoint(from)+Vector3.up*(wide ? 13 : 8);cam.LookAt(at+Vector3.up*(wide ? 1 : 2));
        }
        IEnumerator Act(KaraxAct act,string name,bool safe,Vector3 stand,Action<KaraxStrike,double> dodge,float shot=-.25f,float shot2=.12f)
        {
            boss.ReviewQuiet(true);Stand(stand);yield return Hold(.6f);
            int before=hurt;bool one=false,two=false;boss.ReviewStrike(act);
            float end=Time.realtimeSinceStartup+14;
            yield return Until(()=>boss.KaraxStrikeList.Count>0,name+" begins",4);
            while(boss.ReviewBusy && Time.realtimeSinceStartup<end)
            {
                var k=Strike(act);
                if(k.Kind==act)
                {
                    dodge?.Invoke(k,Now);
                    if(!safe && !one && Now>k.At+shot) { one=true;Frame(act,k);yield return Capture("a-"+name+"-1.png"); }
                    else if(!safe && !two && Now>k.At+shot2) { two=true;Frame(act,k);yield return Capture("a-"+name+"-2.png"); }
                }
                Refill();yield return null;
            }
            int hits=hurt-before;
            Check(safe ? hits==0 : hits>0,name+(safe ? ": answered, nobody is hurt ("+hits+")" : ": ignored, it strikes ("+hits+")"));
        }

        IEnumerator Acts()
        {
            player.Health.OnValueChanged+=Hurt;
            foreach(var e in Summons(true)) { e.karaxDismissed=true;e.TakeDamage(1e6f); }
            boss.ReviewKaraxPhase(1);
            Vector3 c=S.Center;
            yield return Act(KaraxAct.Wave,"wave",false,c,null,-.15f,.9f);
            yield return Act(KaraxAct.Wave,"wave",true,c,(k,now)=>{ if(now>k.At-.3) Stand(k.From+k.To*7+Side(k.To)*(k.Size+1.5f)); });
            yield return Act(KaraxAct.Ring,"ring",false,c,null,-.3f,.6f);
            yield return Act(KaraxAct.Ring,"ring",true,c,(k,now)=>{ float far=Vector3.Distance(Flat(k.From),Flat(c));player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(c,Mathf.Abs(KaraxStrikes.Front(k,now)-far)<2.5f ? 1.4f : .15f)); });
            yield return Act(KaraxAct.Comet,"comet",false,c,null,-.3f,.1f);
            yield return Act(KaraxAct.Comet,"comet",true,c,(k,now)=>{ float a=(float)(now%1000)*6/6f;Stand(c+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*6); });
            yield return Act(KaraxAct.Planet,"planet",false,c,null,-.35f,.12f);
            yield return Act(KaraxAct.Planet,"planet",true,c,(k,now)=>{ if(now>k.At-.6) Stand(k.To+Side(Inward)*(KaraxStrikes.PlanetRadius+1.5f)); });
            Vector3 pulled=Vector3.zero;
            yield return Act(KaraxAct.Well,"well",false,c,(k,now)=>{ if(now<k.At) { pulled=KaraxStrikes.Pull(k,k.To+Side(Inward)*6,k.At-.05);Stand(k.To+Vector3.right*2); } },-.3f,.1f);
            Check(pulled.magnitude>3.5f && pulled.magnitude<6.5f,"the pull is weaker than a hero's run ("+pulled.magnitude.ToString("0.0")+")");
            yield return Act(KaraxAct.Well,"well",true,c,(k,now)=>{ if(now<k.At) Stand(k.To+(c-k.To+Inward).normalized*(KaraxStrikes.WellMouth+2)); });
            yield return Act(KaraxAct.Eclipse,"eclipse",false,c,(k,now)=>{ if(KaraxStrikes.Shade(k,S,player.transform.position,now)>=0) Stand(k.From+Inward*4); },-.35f,.05f);
            yield return Act(KaraxAct.Eclipse,"eclipse",true,c,(k,now)=>
            {
                int count=0;for(int i=0;i<8;i++) if((k.A&1<<i)!=0) { if(count++==0) { Vector3 q=KaraxArena.Projection(S,i,now),d=Flat(q-k.From).normalized;Stand(q+d*1.2f); } }
                if(count<2) Check(false,"an eclipse leaves at least two shadows ("+count+")");
            });
            yield return Act(KaraxAct.Hand,"hand",false,c+Inward*6,null,-.4f,1.6f);
            yield return Act(KaraxAct.Hand,"hand",true,c,(k,now)=>Stand(k.From+KaraxStrikes.Ahead(KaraxStrikes.HandYaw(k,0,now)+180f/k.A)*7));
            yield return Act(KaraxAct.Snap,"snap",false,boss.transform.position+Inward*4,null,-.25f,.08f);
            yield return Act(KaraxAct.Snap,"snap",true,boss.transform.position+Inward*4.2f,(k,now)=>Stand(boss.transform.position+Inward*10));

            // He drinks a lit planet: ignored it goes out, guarded it stays.
            boss.ReviewKaraxPhase(2);var s=S;s.Song.Lit=2;s.Revealed=1;boss.Karax.Value=s;Stand(c+Vector3.right*.5f);yield return Hold(.2f);
            int drunk=S.Song.Planet(1);
            boss.ReviewStrike(KaraxAct.Devour);yield return Hold(3);Frame(KaraxAct.Devour,Strike(KaraxAct.Devour));yield return Capture("a-devour.png");
            for(int tries=0;tries<3 && S.Song.Lit==2 && boss.KaraxStrikeList.Count>0;tries++) yield return Hold(2.6f);
            Check(S.Song.Lit==1 && S.Song.Next()==drunk,"a planet he drinks dry goes out and comes next");
            boss.KaraxMotes.Clear();s=S;s.Song.Lit=2;boss.Karax.Value=s;drunk=S.Song.Planet(1);boss.ReviewStrike(KaraxAct.Devour);
            for(float t=0;t<2.6f && boss.KaraxStrikeList.Count>0;t+=.1f) { Stand(KaraxArena.Projection(S,drunk,Now));yield return Hold(.1f); }
            yield return Hold(.2f);
            Check(S.Song.Lit==2 && S.IsLit(drunk) && boss.KaraxMotes.Count==KaraxRules.PerMinion,"guarded, it stays lit and pays in particles");
            boss.KaraxMotes.Clear();
        }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }

        // ------------------------------------------------------------------ a hero of ordinary speed
        Vector3 at,going;float jump=-1,plannedAt;bool wantJump;
        const float Run=7,JumpTime=.75f,JumpHeight=2.2f;
        static float Height(float t) => t<0 || t>JumpTime ? 0 : 4*JumpHeight*t/JumpTime*(1-t/JumpTime);
        void Plan(KaraxStrike[] strikes)
        {
            float best=float.MaxValue;Vector3 choice=Vector3.zero;bool leap=false;var s=S;double now=Now;
            for(int j=0;j<2;j++)
            {
                if(j==1 && jump>=0) break;
                for(int i=0;i<=48;i++)
                {
                    // Run a way and stop, or run on.
                    Vector3 v=i==48 ? Vector3.zero : Quaternion.Euler(0,i%16*22.5f,0)*Vector3.forward*Run;float stop=i<16 ? 9 : i<32 ? .5f : 1.1f;
                    float cost=j*.6f+(i==48 ? 0 : .1f)+(v-going).magnitude*.015f;Vector3 p=at;float air=j==1 ? 0 : jump;
                    for(float t=0;t<3 && cost<best;t+=.05f)
                    {
                        double then=now+t;Vector3 drift=t<stop ? v : Vector3.zero;
                        foreach(var k in strikes) drift+=KaraxStrikes.Pull(k,p,then);
                        p=Keep(s,p+drift*.05f);float h=air<0 ? 0 : Mathf.Min(Height(air+t-.08f),Height(air+t+.08f));   // with something to spare
                        foreach(var k in strikes) if(KaraxStrikes.Touches(k,s,Nearer(k,p),h,then)) cost+=KaraxStrikes.Damage(k.Kind)/(.35f+t);
                    }
                    cost+=Flat(p-s.Center).magnitude*.03f;
                    if(cost<best) { best=cost;choice=v;leap=j==1; }
                }
            }
            going=choice;wantJump=leap;
        }
        static Vector3 Nearer(in KaraxStrike k,Vector3 p) => k.Kind==KaraxAct.Comet || k.Kind==KaraxAct.Planet || k.Kind==KaraxAct.Well || k.Kind==KaraxAct.Snap ? p+Vector3.ClampMagnitude(Flat(k.To-p),.6f) : p;
        static Vector3 Keep(in KaraxState s,Vector3 p) => s.Center+Vector3.ClampMagnitude(Flat(p-s.Center),s.Radius-1);
        IEnumerator Duel()
        {
            int total=0,combos=0;float worst=0;
            for(int phase=1;phase<=4;phase++)
            {
                boss.ReviewKaraxPhase(phase);yield return Hold(.3f);
                var sets=KaraxCombos.Of(phase);int inPhase=0;lost=0;
                for(int n=0;n<sets.Length;n++)
                {
                    boss.ReviewQuiet(true);at=S.Center-Inward*0+Side(Inward)*3;going=Vector3.zero;jump=-1;Stand(at);yield return Hold(.4f);
                    int before=hurt;boss.ReviewCombo(sets[n]);yield return null;bool shot=false;
                    float end=Time.realtimeSinceStartup+20,began=Time.realtimeSinceStartup;
                    while(boss.ReviewBusy && Time.realtimeSinceStartup<end)
                    {
                        float dt=Mathf.Min(.1f,Time.deltaTime);
                        var list=new System.Collections.Generic.List<KaraxStrike>();foreach(var k in boss.KaraxStrikeList) if(Now>=k.Born) list.Add(k);
                        var strikes=list.ToArray();
                        if(Time.realtimeSinceStartup>plannedAt+.08f) { plannedAt=Time.realtimeSinceStartup;Plan(strikes); }
                        if(wantJump && jump<0) { jump=0;wantJump=false; }
                        else if(jump>=0) { jump+=dt;if(jump>JumpTime) jump=-1; }
                        Vector3 v=going;foreach(var k in strikes) v+=KaraxStrikes.Pull(k,at,Now);
                        at=Keep(S,at+v*dt);player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(at,.1f+Height(jump)));
                        Refill();
                        if(!shot && n>=2 && Time.realtimeSinceStartup>began+2.2f) { shot=true;Overview();StartCoroutine(Capture("d-"+phase+"-"+n+".png")); }
                        yield return null;
                    }
                    int hits=hurt-before;inPhase+=hits;combos++;
                    Log("  phase "+phase+" ["+string.Join(" ",sets[n].Select(b=>b.Act.ToString()))+"] hits "+hits);
                }
                Log("  phase "+phase+": "+inPhase+" hits, "+lost.ToString("0")+" health");total+=inPhase;worst=Mathf.Max(worst,lost);
            }
            Check(total<=combos/3 && worst<player.MaxHealth,"a hero of ordinary speed gets through every combination ("+total+" hits in "+combos+")");
        }
    }
}
#endif
