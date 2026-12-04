using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // The server's side of Karax's attacks: which combination comes next, where each strike goes, whom it hits. Every
    // strike lives in KaraxStrikeList, which the clients draw (KaraxStrike says what each number means).
    public sealed partial class AstralEnemy
    {
        // Created in Awake (a NetworkList must exist before the spawn).
        public NetworkList<KaraxStrike> KaraxStrikeList;
        ushort karaxStrikeSerial;
        // When a strike last hit a hero (ulong.MaxValue: when it landed).
        readonly Dictionary<(ushort,ulong),double> karaxHits=new Dictionary<(ushort,ulong),double>();
        readonly List<KaraxBeat[]> karaxBag=new List<KaraxBeat[]>();
        KaraxBeat[] karaxCombo;int karaxBeat,karaxRound,karaxClaw,karaxRings;
        double karaxComboAt,karaxNextCombo,karaxNextSnap,karaxNextDevour,karaxStillUntil;
        // Comets still to fall on a hero: when the next one is aimed and how many are left.
        readonly Dictionary<ulong,(double At,int Left)> karaxComets=new Dictionary<ulong,(double At,int Left)>();
        readonly float[] karaxHeld=new float[KaraxRules.Planets];
        internal bool KaraxIdle;   // reviews: no attacks of his own

        static KaraxStrike StrikeOf(ref ushort serial,in KaraxState s,KaraxAct kind,double now,float lasts,Vector3 at)
        {
            double strike=now+KaraxCombos.Warn(kind,s.Phase);
            return new KaraxStrike{Id=++serial,Kind=kind,Born=now,At=strike,Until=strike+lasts,From=at,To=at};
        }
        KaraxStrike NewStrike(in KaraxState s,KaraxAct kind,double now,float lasts) => StrikeOf(ref karaxStrikeSerial,s,kind,now,lasts,transform.position);
        bool AnyStrike(Func<KaraxStrike,bool> which) { foreach(var k in KaraxStrikeList) if(which(k)) return true;return false; }
        void ClearStrikes()
        {
            KaraxStrikeList.Clear();karaxComets.Clear();karaxHits.Clear();karaxCombo=null;karaxStillUntil=0;
        }

        // ------------------------------------------------------------------ combinations
        void ResetCombos(double now,float wait,bool fresh)
        {
            karaxBag.Clear();karaxCombo=null;if(fresh) karaxRound=0;
            karaxNextCombo=now+wait;karaxNextSnap=now+2;karaxNextDevour=now+20;
        }

        void TickCombos(ref KaraxState s,double now,AstralPlayer[] players)
        {
            if(KaraxIdle && karaxCombo==null || players.Length==0) return;
            if(karaxCombo==null)
            {
                if(now<karaxNextCombo) return;
                if(karaxBag.Count==0)
                {
                    karaxBag.AddRange(KaraxCombos.Of(s.Phase));
                    // A phase's new attacks open it in order; later rounds are shuffled.
                    if(karaxRound++>0) for(int i=karaxBag.Count-1;i>0;i--) { int j=karaxRandom.Next(i+1);(karaxBag[i],karaxBag[j])=(karaxBag[j],karaxBag[i]); }
                }
                for(int i=0;i<karaxBag.Count && karaxCombo==null;i++)
                {
                    bool free=true;
                    foreach(var beat in karaxBag[i]) if(AnyStrike(k => KaraxCombos.Clash(beat.Act,k.Kind))) free=false;
                    if(free) { karaxCombo=karaxBag[i];karaxBag.RemoveAt(i); }
                }
                if(karaxCombo==null) { karaxNextCombo=now+.5;return; }
                karaxBeat=0;karaxRings=0;karaxComboAt=now;
            }
            while(karaxBeat<karaxCombo.Length && now>=karaxComboAt+karaxCombo[karaxBeat].At) LaunchKarax(s,karaxCombo[karaxBeat++].Act,now,players);
            if(karaxBeat<karaxCombo.Length) return;
            double last=now;
            foreach(var k in KaraxStrikeList) if(k.Kind!=KaraxAct.Devour && k.Kind!=KaraxAct.Snap) last=Math.Max(last,k.Kind==KaraxAct.Hand ? k.Until : k.At);
            foreach(var c in karaxComets.Values) last=Math.Max(last,c.At+c.Left*KaraxCombos.CometGap(s.Phase));
            karaxCombo=null;karaxNextCombo=last+KaraxCombos.Rest(s.Phase,s.Song.Lit,s.Song.Count)+karaxRandom.NextDouble()*.6;
        }

        internal void LaunchKarax(in KaraxState s,KaraxAct act,double now,AstralPlayer[] players)
        {
            if(players.Length==0) return;
            var world=SectorWorld.Instance;
            var hero=players[karaxRandom.Next(players.Length)];
            Vector3 pos=transform.position;
            switch(act)
            {
                case KaraxAct.Wave:
                {
                    var k=NewStrike(s,act,now,0);
                    Vector3 inward=Flat(s.Center-pos);inward=inward.sqrMagnitude>.01f ? inward.normalized : transform.forward;
                    Vector3 dir=Flat(hero.transform.position-pos);dir=dir.sqrMagnitude>.01f ? dir.normalized : inward;
                    dir=Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(inward,dir,Vector3.up),-40,40),Vector3.up)*inward;
                    k.A=(byte)(karaxClaw=1-karaxClaw);k.To=dir;k.Turn=KaraxStrikes.WavePace(s.Phase);k.Size=s.Phase>=4 ? 8.5f : 7.5f;
                    k.From=world.SurfacePoint(pos+dir*(KaraxArena.ShellRadius+1.2f));k.Until=k.At+(s.Radius*2+1)/k.Turn;
                    Launch(k,hero);break;
                }
                case KaraxAct.Ring:
                {
                    var k=NewStrike(s,act,now,0);
                    k.A=(byte)karaxRings++;k.Size=s.Radius*2+2;k.Until=k.At+k.Size/KaraxStrikes.RingSpeed;
                    Launch(k,hero);break;
                }
                case KaraxAct.Comet:
                    // A trail after every hero.
                    foreach(var p in players) karaxComets[p.NetworkObjectId]=(now+.5,KaraxCombos.Comets(s.Phase));
                    EnemySoundClientRpc(GameSound.EnemyWindup,pos+Vector3.up*4,hero.OwnerClientId);
                    break;
                case KaraxAct.Well:
                {
                    var k=NewStrike(s,act,now,.5f);
                    Vector3 middle=Vector3.zero;foreach(var p in players) middle+=p.transform.position;
                    middle/=players.Length;
                    // Between the heroes, well inside the floor, off his own feet.
                    Vector3 at=s.Center+Vector3.ClampMagnitude(Flat(middle-s.Center),Mathf.Max(2,s.Radius-9)),away=Flat(at-pos);
                    if(away.magnitude<8.5f) at=pos+(Flat(s.Center-pos).sqrMagnitude>.1f ? Flat(s.Center-pos).normalized : transform.forward)*8.5f;
                    k.To=world.SurfacePoint(at);Launch(k,hero);break;
                }
                case KaraxAct.Eclipse:
                {
                    var k=NewStrike(s,act,now,.6f);
                    k.A=Shadows(s,k,KaraxCombos.Shades(players.Length));Launch(k,hero);break;
                }
                case KaraxAct.Planet:
                {
                    var k=NewStrike(s,act,now,.5f);
                    // The first of a combination is the group's to catch, when nothing else sends them apart.
                    bool shared=KaraxCombos.Shared(players.Length) && (karaxCombo==null || karaxBeat<=1) && !AnyStrike(o => KaraxCombos.ClashShared(o.Kind));
                    ObserveTarget(hero);
                    Vector3 at=hero.transform.position+Vector3.ClampMagnitude(PredictedFooting(hero.transform.position,Forecast(hero,.5f))-hero.transform.position,2.5f);
                    if(shared)
                    {
                        AstralPlayer mate=null;float best=float.MaxValue;
                        foreach(var p in players) { float d=FlatDistance(p.transform.position,hero.transform.position);if(p!=hero && d<best) { best=d;mate=p; } }
                        if(mate) at=(hero.transform.position+mate.transform.position)*.5f;
                        k.B=1;k.At+=1.1;k.Until+=1.1;
                    }
                    k.To=world.SurfacePoint(s.Center+Vector3.ClampMagnitude(Flat(at-s.Center),s.Radius-2));
                    // One that is not falling already, the giants first.
                    foreach(byte i in new byte[]{4,5,6,7,2,1,3,0}) if(!AnyStrike(o => o.Kind==KaraxAct.Planet && o.A==i)) { k.A=i;break; }
                    Launch(k,hero);break;
                }
                case KaraxAct.Hand:
                {
                    var k=NewStrike(s,act,now,KaraxStrikes.HandTime);
                    k.From=s.Center;k.A=(byte)(s.Phase>=4 ? 3 : 2);
                    // It starts as far from the heroes as it can.
                    float best=-1;
                    for(int i=0;i<12;i++)
                    {
                        float turn=i*15,near=180;
                        foreach(var p in players)
                            for(int a=0;a<k.A;a++) near=Mathf.Min(near,Mathf.Abs(Mathf.DeltaAngle(turn+a*360f/k.A,Vector3.SignedAngle(Vector3.forward,Flat(p.transform.position-s.Center),Vector3.up))));
                        if(near>best) { best=near;k.Turn=turn; }
                    }
                    k.Size=(KaraxStrikes.HandTurn+3*Mathf.Max(0,s.Phase-3))*(karaxRandom.Next(2)*2-1);
                    Launch(k,hero);break;
                }
            }
        }
        void Launch(KaraxStrike k,AstralPlayer toward)
        {
            KaraxStrikeList.Add(k);
            // He stands while his body makes it.
            karaxStillUntil=Math.Max(karaxStillUntil,k.At+(k.Kind==KaraxAct.Hand ? 0 : .5));
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,toward ? toward.OwnerClientId : ulong.MaxValue);
        }

        // Planets whose shadows run far enough inside the floor, spread around him.
        byte Shadows(in KaraxState s,in KaraxStrike k,int count)
        {
            var angles=new List<float>();int mask=0;
            for(int slack=34;slack>=0 && angles.Count<count;slack-=17)
            {
                int from=karaxRandom.Next(8);
                for(int n=0;n<KaraxRules.Planets && angles.Count<count;n++)
                {
                    int i=(from+n*3)%8;
                    if((mask&1<<i)!=0) continue;
                    Vector3 q=KaraxArena.Projection(s,i,k.At),d=Flat(q-k.From);float far=d.magnitude;
                    if(far<4.5f) continue;
                    d/=far;
                    // How far the shadow runs before the edge of the floor.
                    Vector3 o=Flat(q-s.Center);float along=Vector3.Dot(o,d),run=-along+Mathf.Sqrt(Mathf.Max(0,along*along+s.Radius*s.Radius-o.sqrMagnitude));
                    float yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;bool near=false;
                    foreach(float a in angles) near|=Mathf.Abs(Mathf.DeltaAngle(a,yaw))<slack;
                    if(run<3.5f || near) continue;
                    angles.Add(yaw);mask|=1<<i;
                }
            }
            return (byte)mask;
        }

        // A claw closes on a hero at his feet; from the second phase the other claw follows.
        void TrySnap(in KaraxState s,double now,AstralPlayer[] players)
        {
            if(KaraxIdle || now<karaxNextSnap) return;
            AstralPlayer close=null;float best=KaraxStrikes.SnapReach;
            foreach(var p in players) { float d=FlatDistance(p.transform.position,transform.position);if(d<best) { best=d;close=p; } }
            if(!close || AnyStrike(k => k.Kind==KaraxAct.Eclipse)) return;
            Snap(s,now,close);
        }
        internal void Snap(in KaraxState s,double now,AstralPlayer close)
        {
            ObserveTarget(close);
            for(int i=0;i<(s.Phase>=2 ? 2 : 1);i++)
            {
                var k=NewStrike(s,KaraxAct.Snap,now,.35f);
                k.Born+=i*.45;k.At+=i*.45;k.Until+=i*.45;k.A=(byte)i;
                Vector3 aim=PredictedFooting(close.transform.position,Forecast(close,i==0 ? .4f : .9f));
                k.To=SectorWorld.Instance.SurfacePoint(transform.position+Vector3.ClampMagnitude(Flat(aim-transform.position),KaraxStrikes.SnapReach+1.2f));
                Launch(k,close);karaxNextSnap=k.At+2.6;
            }
        }

        // ------------------------------------------------------------------ strikes
        void TickStrikes(ref KaraxState s,double now,AstralPlayer[] players)
        {
            AimComets(s,now,players);
            for(int i=KaraxStrikeList.Count-1;i>=0;i--)
            {
                var k=KaraxStrikeList[i];
                if(k.Kind==KaraxAct.Devour)
                {
                    float shown=k.Size;
                    if(TickDevour(ref s,ref k,now,players)) KaraxStrikeList.RemoveAt(i);
                    else if(k.Size!=shown) KaraxStrikeList[i]=k;
                    continue;
                }
                if(k.Live(now)) StrikeHeroes(s,k,now,players);
                // Kept a moment after its end, so a slow client still sees it out.
                if(now>k.Until+.4) KaraxStrikeList.RemoveAt(i);
            }
        }

        void AimComets(in KaraxState s,double now,AstralPlayer[] players)
        {
            if(karaxComets.Count==0) return;
            bool any=false;
            foreach(var p in players)
            {
                if(!karaxComets.TryGetValue(p.NetworkObjectId,out var c)) continue;
                any=true;
                if(now<c.At) continue;
                var k=NewStrike(s,KaraxAct.Comet,now,.25f);
                k.To=SectorWorld.Instance.SurfacePoint(s.Center+Vector3.ClampMagnitude(Flat(p.transform.position-s.Center),s.Radius));k.A=(byte)c.Left;
                KaraxStrikeList.Add(k);
                if(c.Left<=1) karaxComets.Remove(p.NetworkObjectId);
                else karaxComets[p.NetworkObjectId]=(now+KaraxCombos.CometGap(s.Phase),c.Left-1);
            }
            // Heroes who fell or left draw none.
            if(!any) karaxComets.Clear();
        }

        bool Once(in KaraxStrike k,ulong who,double now,float again=1e9f)
        {
            if(karaxHits.TryGetValue((k.Id,who),out double last) && now<last+again) return false;
            karaxHits[(k.Id,who)]=now;return true;
        }

        void StrikeHeroes(in KaraxState s,in KaraxStrike k,double now,AstralPlayer[] players)
        {
            if(k.Kind==KaraxAct.Eclipse)
            {
                // Everybody at once: a shadow hides one hero, two in it share what it lets through.
                if(!Once(k,ulong.MaxValue,now)) return;
                var under=new int[players.Length];var held=new int[KaraxRules.Planets];
                for(int i=0;i<players.Length;i++) { under[i]=KaraxStrikes.Shade(k,s,players[i].transform.position,now);if(under[i]>=0) held[under[i]]++; }
                for(int i=0;i<players.Length;i++)
                {
                    float share=under[i]<0 ? 1 : KaraxCombos.ShadeShare(held[under[i]]);
                    if(share>0) KaraxHurt(s,players[i],KaraxStrikes.EclipseDamage*share,k.From,share>=1);
                }
                return;
            }
            if(k.Kind==KaraxAct.Planet && k.B==1)
            {
                // The golden planet: caught together, or felt by everybody.
                if(!Once(k,ulong.MaxValue,now)) return;
                int count=0;foreach(var p in players) if(FlatDistance(p.transform.position,k.To)<=KaraxStrikes.PlanetRadius) count++;
                foreach(var p in players)
                    if(count==0) KaraxHurt(s,p,KaraxCombos.SharedMissed,k.To,false);
                    else if(FlatDistance(p.transform.position,k.To)<=KaraxStrikes.PlanetRadius) KaraxHurt(s,p,KaraxCombos.SharedHit(count),k.To,false);
                return;
            }
            if(k.Kind==KaraxAct.Well && Once(k,ulong.MaxValue,now)) Swallow(k,now);
            bool heavy=k.Kind==KaraxAct.Wave || k.Kind==KaraxAct.Snap || k.Kind==KaraxAct.Planet || k.Kind==KaraxAct.Well;
            float again=k.Kind==KaraxAct.Hand ? KaraxStrikes.HandAgain : 1e9f;
            foreach(var p in players)
                if(KaraxStrikes.Touches(k,s,p.transform.position,KaraxHeight(p),now) && Once(k,p.NetworkObjectId,now,again))
                    KaraxHurt(s,p,KaraxStrikes.Damage(k.Kind),k.Kind==KaraxAct.Wave ? p.transform.position-k.To : k.Kind==KaraxAct.Beam ? p.transform.position : k.Kind==KaraxAct.Ring || k.Kind==KaraxAct.Hand ? k.From : k.To,heavy);
        }
        static float KaraxHeight(AstralPlayer p) => p.transform.position.y-SectorWorld.Instance.SurfacePoint(p.transform.position).y;

        // From the third phase a heavy blow knocks the activator out of a hero's hands: its particles lie around.
        void KaraxHurt(in KaraxState s,AstralPlayer p,float damage,Vector3 from,bool heavy)
        {
            float before=p.Health.Value;
            p.ReceiveDamage(damage,from);
            if(heavy && s.Phase>=3 && s.Mode==KaraxMode.Gather && p.Health.Value<before && p.KaraxHeld.Activator) DropCarry(p);
        }
        void DropCarry(AstralPlayer p)
        {
            var carry=p.KaraxHeld;
            if(carry.Empty) return;
            p.KaraxLoad.Value=0;
            SpawnKaraxMotes(p.transform.position,carry.Rune,carry.Activator ? KaraxRules.PerActivator : carry.Count);
            KaraxEventClientRpc(KaraxEvent.Knocked,(byte)carry.Rune,0,p.transform.position+Vector3.up,p.NetworkObjectId);
        }
        // Whoever fell leaves what they carried for the others.
        void DropFallen()
        {
            foreach(var p in RunDirector.Players) if(p && p.Health.Value<=0 && p.KaraxLoad.Value!=0) DropCarry(p);
        }

        // The black hole takes what lies around into its mouth and crushes the minions it has caught.
        void Swallow(in KaraxStrike k,double now)
        {
            var world=SectorWorld.Instance;
            for(int i=0;i<KaraxMotes.Count;i++)
            {
                var m=KaraxMotes[i];
                if(m.State!=KaraxMote.Loose || now<m.At+KaraxArena.MoteFlight || FlatDistance(m.To,k.To)>KaraxStrikes.WellReach*.8f) continue;
                float a=(float)(karaxRandom.NextDouble()*Math.PI*2),r=.5f+(float)karaxRandom.NextDouble()*2;
                m.From=m.To+Vector3.up*.5f;m.To=world.SurfacePoint(k.To+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r);m.At=now;KaraxMotes[i]=m;
            }
            foreach(var e in Live.ToArray())
                if(e && e.IsSpawned && e.Health.Value>0 && e.IsKaraxSummon && FlatDistance(e.transform.position,k.To)<=KaraxStrikes.WellMouth+.5f) e.TakeDamage(e.HealthCap.Value*.75f);
        }

        // ------------------------------------------------------------------ he drinks the planets' light
        void TryDevour(in KaraxState s,double now,AstralPlayer[] players)
        {
            if(KaraxIdle || s.Phase<2 || now<karaxNextDevour || karaxCombo!=null || karaxComets.Count>0 || players.Length==0 || s.Song.Lit==0 || s.Song.Half!=0) return;
            if(AnyStrike(k => KaraxCombos.Clash(KaraxAct.Devour,k.Kind))) return;
            BeginDevour(s,now,players.Length);
        }
        internal void BeginDevour(in KaraxState s,double now,int standing)
        {
            int count=KaraxCombos.Devoured(standing,s.Song.Lit);
            for(int i=0;i<count;i++)
            {
                var k=NewStrike(s,KaraxAct.Devour,now,0);
                k.A=(byte)s.Song.Planet(s.Song.Lit-1-i);karaxHeld[k.A]=0;KaraxStrikeList.Add(k);
            }
            karaxStillUntil=Math.Max(karaxStillUntil,now+2);
            karaxNextDevour=now+KaraxCombos.DevourRest(s.Phase);
            KaraxEventClientRpc(KaraxEvent.Devour,(byte)count,0,transform.position,0);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
        }
        // Returns true when it is over.
        bool TickDevour(ref KaraxState s,ref KaraxStrike k,double now,AstralPlayer[] players)
        {
            if(s.Mode!=KaraxMode.Gather || !s.IsLit(k.A)) return true;
            Vector3 at=KaraxArena.Projection(s,k.A,now);
            foreach(var p in players)
                if(FlatDistance(p.transform.position,at)<=KaraxArena.ProjectionRadius+.3f) { karaxHeld[k.A]+=Time.deltaTime/KaraxCombos.DevourHold;break; }
            // Sent in steps: the whole list item goes out whenever it changes.
            k.Size=Mathf.Floor(Mathf.Clamp01(karaxHeld[k.A])*10)/10;
            if(karaxHeld[k.A]>=1)
            {
                // The light springs back: a few particles of the rune the next planet wants.
                int next=s.Song.Next();
                if(next>=0) SpawnKaraxMotes(at,s.Song.Rune(next),KaraxRules.PerMinion);
                KaraxEventClientRpc(KaraxEvent.Saved,k.A,0,at,0);
                return true;
            }
            if(now<k.At) return false;
            if(s.Song.Lose(k.A)) KaraxEventClientRpc(KaraxEvent.Devoured,k.A,s.Song.Lit,at,0);
            return true;
        }

        // The owner of a hero adds this to its own steering.
        internal static Vector3 KaraxDrift(Vector3 at)
        {
            var boss=KaraxBoss;Vector3 v=Vector3.zero;
            if(boss) foreach(var k in boss.KaraxStrikeList) v+=KaraxStrikes.Pull(k,at,boss.Now);
            return v;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void ReviewQuiet(bool on) { KaraxIdle=on;karaxMinionWaveAt=on ? 1e12 : Now+2;ClearStrikes();ResetCombos(Now,3,true); }
        internal void ReviewCombo(KaraxBeat[] combo) { karaxCombo=combo;karaxBeat=karaxRings=0;karaxComboAt=Now; }
        internal bool ReviewBusy => karaxCombo!=null || karaxComets.Count>0 || KaraxStrikeList.Count>0;
        internal void ReviewKaraxPhase(int phase)
        {
            var s=Karax.Value;s.Phase=(byte)phase;s.Mode=KaraxMode.Gather;s.ModeAt=Now;StartMelody(ref s,phase);Health.Value=HealthCap.Value*(KaraxRules.Floor(phase)+.25f);Karax.Value=s;ReviewQuiet(true);
        }
        internal void ReviewStrike(KaraxAct act)
        {
            karaxCombo=null;karaxBeat=0;karaxRings=0;
            var players=KaraxPlayers();
            if(act==KaraxAct.Snap) Snap(Karax.Value,Now,players[0]);
            else if(act==KaraxAct.Devour) BeginDevour(Karax.Value,Now,players.Length);
            else LaunchKarax(Karax.Value,act,Now,players);
        }
#endif
    }
}
