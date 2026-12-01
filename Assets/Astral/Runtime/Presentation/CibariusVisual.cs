using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Draws Cibarius from the replicated fight state on every client: the procedural pose of the authored rig
    // (CibariusRig), the arena marks (mycelium strips, reflectors, waves, spores, phase-2 notches, the phase-3
    // path), the synthesised bell and the death of the idol. Presentation only: nothing here decides the fight.
    public sealed class CibariusVisual : MonoBehaviour
    {
        static readonly Color Mycelium=new Color(.62f,.5f,.82f,.5f),Amber=new Color(1,.68f,.28f,1),Danger=new Color(1,.42f,.24f,1),
            SporeTint=new Color(.55f,.86f,.34f,1),Clean=new Color(1,.88f,.58f,1),Pale=new Color(.78f,.72f,.95f,1);

        AstralEnemy enemy;
        CibariusRig rig;
        readonly CibariusPose pose=new CibariusPose(),target=new CibariusPose();
        Arena arena;
        AudioSource voice;
        double heardFirst=-1,heardSecond=-1;
        int seenPhase,seenSerial=-1;
        byte flashedReturns,seenCracked;
        float lastHealth=-1,hitFlash,phaseFlash,strikeFlash;
        readonly float[] supportFlash=new float[3],reflectorFlash=new float[3];
        Vector3 lowTop;Quaternion lowTilt=Quaternion.identity;
        // Death (on the detached remains): seconds since the killing blow, and its direction.
        bool dying;float deathTime;Vector3 deathBlow,sinkFrom,bellFrom;Quaternion tiltFrom=Quaternion.identity;
        // Walking: planted feet that step one at a time; the smoothed travel; the last limb strike and cast heard.
        float moving;Vector3 lastPosition,travel;bool hasLast,feetReady;double heardLimb=-1,heardCast=-1;
        readonly Vector3[] planted=new Vector3[3],stepFrom=new Vector3[3],stepTo=new Vector3[3];
        readonly float[] stepT={-1,-1,-1};
        // The death: mushrooms, arcs and the mycelium bloom (on the detached remains).
        DeathBloom bloom;

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            if(rig==null) rig=CibariusRig.Create(owner.transform);
            if(arena==null && SectorWorld.Instance) arena=new Arena(owner.CibariusAnchor);
            if(!voice)
            {
                var go=new GameObject("Cibarius bell voice");go.transform.SetParent(transform,false);
                voice=go.AddComponent<AudioSource>();
                voice.playOnAwake=false;voice.spatialBlend=.7f;voice.rolloffMode=AudioRolloffMode.Linear;
                voice.minDistance=12;voice.maxDistance=70;voice.dopplerLevel=0;
            }
            lastHealth=owner.Health.Value;
        }

        void OnDestroy()
        {
            rig?.Destroy();rig=null;
            arena?.Destroy();arena=null;
        }

        void LateUpdate()
        {
            if(dying) { TickDeath();return; }
            if(!enemy || rig==null) return;
            if(arena==null && SectorWorld.Instance) arena=new Arena(enemy.CibariusAnchor);
            var s=enemy.Cibarius.Value;
            double now=enemy.ServerNow;
            float dt=Time.deltaTime;
            Events(s,now);
            Clear(target);
            PoseFight(s,now);
            Smooth(dt);
            rig.Apply(pose);
            arena?.Draw(enemy,s,enemy.CibariusArmed.Value,now,reflectorFlash,dt);
            for(int i=0;i<3;i++) { supportFlash[i]=Mathf.MoveTowards(supportFlash[i],0,dt*1.6f);reflectorFlash[i]=Mathf.MoveTowards(reflectorFlash[i],0,dt*2.5f); }
            hitFlash=Mathf.MoveTowards(hitFlash,0,dt*3);phaseFlash=Mathf.MoveTowards(phaseFlash,0,dt*.7f);strikeFlash=Mathf.MoveTowards(strikeFlash,0,dt*2.2f);
        }

        // One-shot reactions noticed from the state: rings, returned waves, hits, the crack, a new phase.
        void Events(in CibariusState s,double now)
        {
            if(s.Serial!=seenSerial) { seenSerial=s.Serial;flashedReturns=0; }
            if(s.Mode==CibariusMode.Ring || s.Mode==CibariusMode.Rest)
            {
                if(s.StrikeFirst>0 && now>=s.StrikeFirst && heardFirst!=s.StrikeFirst)
                {
                    heardFirst=s.StrikeFirst;
                    if(now-s.StrikeFirst<.5) Ring(s.Phase==3 ? .82f : 1,1,s.First);
                    if(s.Phase==3) for(int i=0;i<3;i++) if(i!=s.First) arena?.SporeBurst(enemy.transform,i);
                }
                if(s.Second!=CibariusState.NoSector && s.StrikeSecond>0 && now>=s.StrikeSecond && heardSecond!=s.StrikeSecond)
                {
                    heardSecond=s.StrikeSecond;
                    if(now-s.StrikeSecond<.5) Ring(1.19f,.95f,s.Second);
                }
            }
            for(int i=0;i<3;i++)
            {
                if(!s.Has(s.Returned,i) || (flashedReturns&(1<<i))!=0) continue;
                double strike=i==s.First ? s.StrikeFirst : i==s.Second ? s.StrikeSecond : 0;
                if(strike<=0) continue;
                double arrival=CibariusArena.Arrival(strike);
                if(now>=arrival && reflectorFlash[i]<.5f && now<arrival+.2) reflectorFlash[i]=1;
                if(now<arrival+CibariusArena.ReturnTravel) continue;
                flashedReturns|=(byte)(1<<i);
                supportFlash[i]=1;
                Play(Thud,.9f,.55f,CibariusArena.Foot(enemy.transform,i)+Vector3.up);
            }
            if(s.Cracked!=0 && seenCracked==0)
            {
                arena?.Shards(rig.BellCenter,26);
                Play(Bell,.62f,.9f,rig.BellCenter);
            }
            seenCracked=s.Cracked;
            if(s.Phase>seenPhase)
            {
                if(seenPhase!=0)
                {
                    phaseFlash=1;
                    Play(Bell,.5f,1,rig.BellCenter);
                    arena?.Puff(enemy.transform.position+Vector3.up*6.5f,60,3.5f);
                }
                seenPhase=s.Phase;
            }
            if(s.LimbAt>0 && now>=s.LimbAt && heardLimb!=s.LimbAt)
            {
                heardLimb=s.LimbAt;
                if(now-s.LimbAt<.4)
                {
                    Play(Thud,s.Rage!=0 ? .8f : .95f,.8f,s.LimbPoint+Vector3.up);
                    arena?.Puff(s.LimbPoint+Vector3.up*.3f,24,2.6f);
                    var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
                    if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,s.LimbPoint)<12)
                        view.Shake(s.Rage!=0 ? .14f : .09f,.3f,local.transform.position-s.LimbPoint);
                }
            }
            if(s.Cast!=0 && s.CastAt>0 && now>=s.CastAt && heardCast!=s.CastAt)
            {
                heardCast=s.CastAt;
                if(now-s.CastAt<.4)
                {
                    if(s.Cast==(byte)CibariusCast.Mortar) { arena?.Puff(enemy.transform.position+Vector3.up*6.5f,60,4.5f);Play(Thud,.6f,.5f,enemy.transform.position+Vector3.up*6); }
                    else if(s.Cast==(byte)CibariusCast.Toll) { strikeFlash=1;Play(Bell,.74f,1,rig.BellCenter);arena?.Puff(enemy.transform.position+Vector3.up*.4f,40,5); }
                }
            }
            float health=enemy.Health.Value;
            if(lastHealth>=0 && health<lastHealth-.01f) hitFlash=1;
            lastHealth=health;
        }

        void Ring(float pitch,float gain,int sector)
        {
            strikeFlash=1;
            Play(Bell,pitch,gain,rig.BellCenter);
            if(sector>=0 && sector<3) supportFlash[sector]=Mathf.Max(supportFlash[sector],.7f);
        }

        void Play(AudioClip clip,float pitch,float gain,Vector3 at)
        {
            if(!voice || !clip) return;
            voice.transform.position=at;voice.pitch=pitch;
            voice.PlayOneShot(clip,gain*.85f);
        }

        void PoseFight(in CibariusState s,double now)
        {
            float t=Time.time;
            var boss=enemy.transform;
            // Breathing.
            target.Drop=.06f*Mathf.Sin(t*.9f);
            target.PlateOpen=3+2*Mathf.Sin(t*.9f+.6f);
            for(int i=0;i<3;i++) target.Rim[i]=2*Mathf.Sin(t*.7f+i*2.1f);
            target.Lean=new Vector3(Mathf.Sin(t*.37f),0,Mathf.Cos(t*.29f))*1.2f;

            // The stomp: every ring of the series lifts the foot of the sector whose reflector to stand on and
            // slams it down toward it; the wave leaves the trunk at the slam. The bell just hangs and rattles.
            float windup=0;int windSector=-1;
            if(s.First!=CibariusState.NoSector && s.First<3)
            {
                float k=Stomp(s.First,now,s.ModeAt,s.StrikeFirst);
                if(k>windup) { windup=k;windSector=s.First; }
            }
            if(s.Second!=CibariusState.NoSector && s.Second<3)
            {
                float k=Stomp(s.Second,now,s.StrikeFirst+.3,s.StrikeSecond);
                if(k>windup) { windup=k;windSector=s.Second; }
            }
            if(s.Mode!=CibariusMode.Ring && s.Mode!=CibariusMode.Rest) { windup=0;windSector=-1; }
            target.BellYaw=rig.RestYaw;
            target.BellSwing=rig.RestSwing;
            target.PlateOpen+=windup*14;
            if(windup>.6f) target.BellRattle=(windup-.6f)*10;

            Walk(s,now,boss);
            Limb(s,now,boss);
            Cast(s,now,boss);
            if(s.Rage!=0)
            {
                // Enraged: the plates shudder, the light runs hot.
                float pulse=.5f+.5f*Mathf.Sin(t*9);
                target.PlateTwitch=4*Mathf.Sin(t*31);
                target.Glow[0]+=1.2f+pulse;
                for(int i=1;i<4;i++) target.Glow[i]+=.8f*pulse;
                target.Lean+=new Vector3(Mathf.Sin(t*13),0,Mathf.Cos(t*11))*1.5f;
            }

            // Supports: phase 1 dims each one a returned wave struck; the wound-up sector glows.
            for(int i=0;i<3;i++)
            {
                float g=1.1f;
                if(i==windSector) g+=windup*2.2f;
                g+=supportFlash[i]*3;
                target.Glow[i+1]=g;
            }
            target.Glow[0]=1+phaseFlash*1.5f;
            target.Glow[4]=1.2f+strikeFlash*2.5f+hitFlash*2;

            // Phase 3: one support drags and the idol limps toward it.
            if(s.Phase==3 && s.DragLeg<3 && s.Mode!=CibariusMode.Roam && s.Mode!=CibariusMode.Gather)
            {
                int d=s.DragLeg;
                Vector3 dir=rig.SectorDirection(d),side=Vector3.Cross(Vector3.up,dir);
                target.Lean+=dir*5;
                target.Drop+=.3f;
                target.FootShift[d]+=side*(Mathf.Sin(t*.55f)*.45f)-dir*.25f;
                target.Bulge[d]=.3f+.12f*Mathf.Sin(t*1.7f);
                target.Glow[d+1]*=.75f+.25f*Mathf.PerlinNoise(t*6,d);
                target.CapSkew+=dir*4;
            }

            // The bell comes down into the window and goes back up.
            float lower=0;
            float since=(float)(now-s.ModeAt);
            if(s.Mode==CibariusMode.Sag) lower=Ease(Mathf.Clamp01(since/(CibariusArena.SagTime*.65f)));
            else if(s.Mode==CibariusMode.Window) lower=1;
            else if(s.Mode==CibariusMode.Rise) lower=1-Ease(Mathf.Clamp01((since-CibariusArena.RiseTime*.4f)/(CibariusArena.RiseTime*.55f)));
            if(s.Mode==CibariusMode.Sag || s.Mode==CibariusMode.Window || s.Mode==CibariusMode.Rise)
            {
                int ws=Mathf.Min(s.WindowSector,(byte)2);
                Vector3 center=enemy.CibariusLowBell(s);
                if(s.Cracked!=0)
                {
                    Vector3 along=Quaternion.AngleAxis(22,Vector3.up)*CibariusArena.Direction(boss,ws);
                    lowTilt=Quaternion.AngleAxis(90,Vector3.Cross(Vector3.down,along).normalized);
                    lowTop=center-along*(rig.BellLength*.5f);
                }
                else { lowTilt=Quaternion.identity;lowTop=center+Vector3.up*(rig.BellLength*.5f); }
                Vector3 toward=center-boss.position;toward.y=0;toward=toward.sqrMagnitude>1e-4f ? toward.normalized : boss.forward;
                target.Lean+=toward*(14*lower);
                target.CapSkew+=toward*(6*lower);
                target.Drop+=.75f*lower;
                for(int i=0;i<3;i++) target.Rim[i]+=12*lower;
                target.PlateOpen+=30*lower;
                if(s.Mode==CibariusMode.Window)
                {
                    target.BellSway=Vector3.Cross(Vector3.up,toward)*(Mathf.Sin(t*1.4f)*3);
                    target.Glow[4]=1.6f+.6f*Mathf.Sin(t*5)+hitFlash*2.5f;
                    if(s.Cracked!=0) target.Glow[4]*=.55f+.45f*Mathf.PerlinNoise(t*9,1);
                }
            }
            target.BellLower=lower;target.BellLowTop=lowTop;target.BellLowTilt=lowTilt;
            if(hitFlash>0) { target.BellRattle=Mathf.Max(target.BellRattle,hitFlash*5);target.PlateTwitch=hitFlash*6*Mathf.Sin(t*40); }
        }

        // A ring's stomp on the foot of its sector: lift through the windup, slam at the strike, settle after.
        // Returns the windup progress (0 outside it).
        float Stomp(int sector,double now,double start,double strike)
        {
            if(strike<=0 || now<start) return 0;
            Vector3 dir=rig.SectorDirection(sector);
            float lift,reach,k=0;
            if(now<strike)
            {
                float span=Mathf.Max(.05f,(float)(strike-start));
                k=Mathf.Clamp01((float)(now-start)/span);
                lift=k<.8f ? Ease(k/.8f) : 1-Mathf.Pow((k-.8f)/.2f,2);
                reach=Ease(k);
            }
            else
            {
                float d=(float)(now-strike);
                if(d>1.2f) return 0;
                lift=0;reach=Mathf.Clamp01(1-d/.9f);
                target.Drop+=.25f*Mathf.Exp(-d*6);
            }
            target.FootShift[sector]+=dir*(1.1f*reach)+Vector3.up*(2.1f*lift);
            target.Lean+=dir*(6*reach-3*lift);
            target.CapSkew+=dir*(4*reach);
            target.Rim[sector]+=lift*10;
            return k;
        }

        // On foot: each support stays planted on the floor while the body moves over it, and steps (one at a time)
        // once it trails too far behind where it wants to stand; the body dips on every footfall and sways toward
        // the lifted leg.
        void Walk(in CibariusState s,double now,Transform boss)
        {
            float dt=Mathf.Max(Time.deltaTime,1e-4f);
            Vector3 position=boss.position;
            if(!hasLast) { lastPosition=position;hasLast=true; }
            Vector3 step=position-lastPosition;step.y=0;lastPosition=position;
            bool snapped=step.magnitude>3;
            if(snapped) step=Vector3.zero;
            travel=Vector3.Lerp(travel,step/dt,1-Mathf.Exp(-dt*8));
            float speed=travel.magnitude;
            moving=Mathf.MoveTowards(moving,Mathf.Clamp01(speed/1.2f),dt*3);
            Vector3 heading=speed>.05f ? travel/speed : boss.forward;
            if(!feetReady || snapped)
            {
                for(int i=0;i<3;i++) { planted[i]=Ground(CibariusArena.Foot(boss,i));stepT[i]=-1; }
                feetReady=true;
            }
            bool raging=s.Rage!=0;
            float stepTime=Mathf.Lerp(.62f,.34f,Mathf.InverseLerp(1,4,speed))*(raging ? .85f : 1);
            int active=-1;
            for(int i=0;i<3;i++)
            {
                // A leg busy with a stomp or a strike keeps its own pose; it stands back on its mark after.
                if(s.LimbAt>0 && i==s.LimbLeg && now<s.LimbAt+1.1) { planted[i]=Ground(CibariusArena.Foot(boss,i));stepT[i]=-1;continue; }
                if(stepT[i]<0) continue;
                stepT[i]+=dt/stepTime;
                if(stepT[i]>=1) { planted[i]=stepTo[i];stepT[i]=-1;Footfall(planted[i],raging); }
                else active=i;
            }
            if(active<0)
            {
                float worst=moving>.1f ? .7f : .25f;int best=-1;Vector3 bestWant=Vector3.zero;
                for(int i=0;i<3;i++)
                {
                    if(s.LimbAt>0 && i==s.LimbLeg && now<s.LimbAt+1.1) continue;
                    Vector3 want=Ground(CibariusArena.Foot(boss,i)+heading*(Mathf.Min(speed,4)*stepTime*.9f));
                    float d=Flat(planted[i]-want).magnitude;
                    if(d>worst) { worst=d;best=i;bestWant=want; }
                }
                if(best>=0) { stepFrom[best]=planted[best];stepTo[best]=bestWant;stepT[best]=0;active=best; }
            }
            for(int i=0;i<3;i++)
            {
                if(s.LimbAt>0 && i==s.LimbLeg && now<s.LimbAt+1.1) continue;
                Vector3 foot=planted[i];
                if(stepT[i]>=0)
                {
                    float u=stepT[i];
                    foot=Vector3.Lerp(stepFrom[i],stepTo[i],Ease(u))+Vector3.up*(Mathf.Sin(u*Mathf.PI)*(raging ? 1.35f : 1.05f));
                    Vector3 legDir=rig.SectorDirection(i);
                    target.Lean+=legDir*(-2.5f*Mathf.Sin(u*Mathf.PI));
                    target.Bulge[i]+=.25f*Mathf.Sin(u*Mathf.PI);
                    target.Rim[i]-=4*Mathf.Sin(u*Mathf.PI);
                }
                target.FootShift[i]+=foot-CibariusArena.Foot(boss,i);
            }
            if(moving<.01f) return;
            target.Lean+=heading*(5*moving);
            target.CapSkew+=heading*(-3*moving);
            float stride=active>=0 ? Mathf.Sin(stepT[active]*Mathf.PI) : 0;
            target.Drop+=(.22f-.2f*stride)*moving;
            target.PlateOpen+=2*stride;
        }
        static Vector3 Ground(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }

        void Footfall(Vector3 at,bool raging)
        {
            Play(Thud,raging ? 1.25f : 1.45f,raging ? .4f : .28f,at+Vector3.up*.5f);
            arena?.Puff(at+Vector3.up*.2f,raging ? 14 : 8,1.6f);
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,at)<11)
                view.Shake(raging ? .05f : .03f,.18f,local.transform.position-at);
        }

        // The special attacks' windups: the cap swells and the plates gape before the spore mortar; the bell
        // swings back before its toll.
        void Cast(in CibariusState s,double now,Transform boss)
        {
            if(s.Cast==0 || s.CastAt<=0 || now<s.CastFrom || now>s.CastAt+1.2) return;
            float k=now<s.CastAt ? Mathf.Clamp01((float)((now-s.CastFrom)/System.Math.Max(.05,s.CastAt-s.CastFrom))) : 0;
            float after=now>=s.CastAt ? Mathf.Exp(-(float)(now-s.CastAt)*4) : 0;
            Vector3 toward=Flat(s.CastPoint-boss.position);toward=toward.sqrMagnitude>.01f ? toward.normalized : boss.forward;
            if(s.Cast==(byte)CibariusCast.Mortar)
            {
                target.Lean+=toward*(-9*Ease(k)+12*after);
                target.PlateOpen+=38*Ease(k)+10*after;
                target.CapSkew+=toward*(-6*k);
                target.Glow[0]+=2.5f*k;
                for(int i=0;i<3;i++) target.Rim[i]-=10*k;
            }
            else if(s.Cast==(byte)CibariusCast.Toll)
            {
                target.BellSwing=Mathf.Lerp(rig.RestSwing,.9f,Ease(k))*(1-after)+after*.3f*Mathf.Sin((float)(now-s.CastAt)*14);
                target.BellYaw=Mathf.Atan2(-toward.x,-toward.z)*Mathf.Rad2Deg;
                target.BellRattle=Mathf.Max(target.BellRattle,6*k+8*after);
                target.Drop+=.35f*k;
                target.Glow[4]+=3*k+4*after;
            }
        }

        // A limb strike: the foot rises high, then stamps onto the marked spot.
        void Limb(in CibariusState s,double now,Transform boss)
        {
            if(s.LimbAt<=0 || s.LimbLeg>2 || now<s.LimbFrom || now>s.LimbAt+1.1) return;
            int leg=s.LimbLeg;
            Vector3 toPoint=s.LimbPoint-CibariusArena.Foot(boss,leg);toPoint.y=0;
            Vector3 dir=toPoint.sqrMagnitude>1e-4f ? toPoint.normalized : boss.forward;
            Vector3 shift;
            if(now<s.LimbAt)
            {
                float k=Mathf.Clamp01((float)((now-s.LimbFrom)/System.Math.Max(.05,s.LimbAt-s.LimbFrom)));
                float raise=Ease(Mathf.Clamp01(k/.75f));
                shift=toPoint*(.45f*raise)+Vector3.up*(2.8f*raise);
                if(k>.82f) { float u=(k-.82f)/.18f;shift=Vector3.Lerp(shift,toPoint,u*u); }
                target.Lean+=dir*(-4*raise);
                target.PlateOpen+=raise*10;
            }
            else
            {
                float d=(float)(now-s.LimbAt);
                float back=Mathf.Clamp01((d-.35f)/.7f);
                shift=Vector3.Lerp(toPoint,Vector3.zero,Ease(back));
                target.Lean+=dir*(9*(1-back));
                target.Drop+=.3f*Mathf.Exp(-d*7);
            }
            target.FootShift[leg]=shift;
        }

        static float Ease(float x) => x*x*(3-2*x);

        void Smooth(float dt)
        {
            float k=1-Mathf.Exp(-dt*12),slow=1-Mathf.Exp(-dt*6);
            pose.Lean=Vector3.Lerp(pose.Lean,target.Lean,k);
            pose.CapSkew=Vector3.Lerp(pose.CapSkew,target.CapSkew,k);
            pose.Drop=Mathf.Lerp(pose.Drop,target.Drop,slow);
            for(int i=0;i<3;i++)
            {
                pose.Rim[i]=Mathf.Lerp(pose.Rim[i],target.Rim[i],k);
                pose.Bulge[i]=Mathf.Lerp(pose.Bulge[i],target.Bulge[i],slow);
                pose.FootShift[i]=Vector3.Lerp(pose.FootShift[i],target.FootShift[i],1-Mathf.Exp(-Time.deltaTime*16));
            }
            pose.PlateOpen=Mathf.Lerp(pose.PlateOpen,target.PlateOpen,k);
            pose.PlateTwitch=target.PlateTwitch;
            pose.BellYaw=target.BellYaw;pose.BellSwing=target.BellSwing;
            pose.BellLower=Mathf.Lerp(pose.BellLower,target.BellLower,1-Mathf.Exp(-dt*10));
            pose.BellLowTop=target.BellLowTop;pose.BellLowTilt=target.BellLowTilt;
            pose.BellSway=Vector3.Lerp(pose.BellSway,target.BellSway,k);
            pose.BellRattle=target.BellRattle;
            for(int i=0;i<5;i++) pose.Glow[i]=Mathf.Lerp(pose.Glow[i],target.Glow[i],k);
        }

        static void Clear(CibariusPose p)
        {
            p.Lean=p.CapSkew=Vector3.zero;p.Drop=0;
            for(int i=0;i<3;i++) { p.Rim[i]=0;p.Bulge[i]=0;p.FootShift[i]=Vector3.zero; }
            p.PlateOpen=p.PlateTwitch=0;p.BellYaw=p.BellSwing=p.BellLower=p.BellRattle=0;
            p.BellLowTop=Vector3.zero;p.BellLowTilt=Quaternion.identity;p.BellSway=Vector3.zero;
            for(int i=0;i<5;i++) p.Glow[i]=1;
        }

        // ---- Death: the remains leave the despawning enemy and play out on their own object. ----
        public void Die(Vector3 blow)
        {
            if(rig==null) { Destroy(this);return; }
            var go=new GameObject("Cibarius remains");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.transform.position=enemy ? enemy.transform.position : rig.Model.position;
            var remains=go.AddComponent<CibariusVisual>();
            rig.Detach(go.transform);
            remains.rig=rig;remains.arena=arena;remains.enemy=null;
            remains.pose.Lean=pose.Lean;remains.pose.Drop=pose.Drop;remains.pose.BellYaw=pose.BellYaw;remains.pose.BellSwing=pose.BellSwing;
            remains.bellFrom=pose.BellLower>.5f ? pose.BellLowTop : rig.BellTop;remains.tiltFrom=pose.BellLower>.5f ? pose.BellLowTilt : Quaternion.identity;
            for(int i=0;i<5;i++) remains.pose.Glow[i]=pose.Glow[i];
            blow.y=0;remains.deathBlow=blow.sqrMagnitude>1e-4f ? blow.normalized : -go.transform.forward;
            remains.dying=true;remains.sinkFrom=rig.Model.localPosition;
            var v=new GameObject("Cibarius death voice");v.transform.SetParent(go.transform,false);
            remains.voice=v.AddComponent<AudioSource>();
            remains.voice.spatialBlend=.6f;remains.voice.minDistance=14;remains.voice.maxDistance=80;remains.voice.rolloffMode=AudioRolloffMode.Linear;remains.voice.dopplerLevel=0;
            remains.Play(Bell,.66f,1.1f,rig.BellCenter);
            remains.Play(Thud,.7f,1,go.transform.position+Vector3.up);
            arena?.Shards(rig.BellCenter,40);
            rig=null;arena=null;
            Destroy(this);
        }

        // The death, as the blight takes its own god: he convulses with escaping energy, mushrooms overgrow him
        // and spores pour off him, he bursts, mycelium shoots out across the floor in every direction, and then
        // all of it crumbles to dust.
        const float ConvulseEnd=3.1f,BurstAt=3.2f,DeathLength=9.5f;
        void TickDeath()
        {
            deathTime+=Time.deltaTime;
            float t=deathTime;
            if(rig==null || t>DeathLength) { bloom?.Destroy();bloom=null;rig?.Destroy();arena?.Destroy();rig=null;arena=null;Destroy(gameObject);return; }
            bloom??=new DeathBloom(transform,rig);
            bool burst=t>=BurstAt;
            if(!burst)
            {
                // Convulsions: the energy tears at him harder and harder; the light flickers white.
                float k=Mathf.Clamp01(t/ConvulseEnd);
                float shake=(4+12*k*k);
                Vector3 side=Vector3.Cross(Vector3.up,deathBlow);
                pose.Lean=deathBlow*(3+4*k)+new Vector3(Mathf.PerlinNoise(t*19,1)-.5f,0,Mathf.PerlinNoise(t*21,7)-.5f)*2*shake+side*Mathf.Sin(t*31)*k*3;
                pose.CapSkew=new Vector3(Mathf.Sin(t*27),0,Mathf.Cos(t*23))*(3+6*k);
                pose.Drop=.6f*k+.15f*Mathf.Sin(t*40)*k;
                for(int i=0;i<3;i++)
                {
                    pose.Bulge[i]=.5f*k+.2f*Mathf.Sin(t*17+i*2);
                    pose.FootShift[i]=Vector3.up*(Mathf.Max(0,Mathf.Sin(t*13+i*2.1f))*.35f*k);
                    pose.Rim[i]=18*k+8*Mathf.Sin(t*29+i);
                }
                pose.PlateOpen=20+30*k;pose.PlateTwitch=12*Mathf.Sin(t*47);
                pose.BellLower=0;pose.BellSwing=.3f+.4f*k;pose.BellYaw=t*240;pose.BellRattle=10+10*k;pose.BellSway=Vector3.zero;
                float flicker=Mathf.PerlinNoise(t*25,3)>.45f ? 1 : .25f;
                for(int i=0;i<5;i++) pose.Glow[i]=(1.5f+5*k)*flicker*(i==4 ? 1.3f : 1);
                rig.Apply(pose);
                if(arena!=null && t>.7f) arena.Puff(bloom.RandomBodyPoint(),Mathf.RoundToInt(Time.deltaTime*(30+120*k)),1.2f+2*k);
                arena?.Fade(1-Mathf.Clamp01(t/2));
            }
            bloom.Tick(t,BurstAt,DeathLength,arena,this);
            if(burst && !bloom.Burst)
            {
                bloom.Burst=true;
                Play(Bell,.42f,1.2f,transform.position+Vector3.up*4);
                Play(Thud,.55f,1,transform.position+Vector3.up);
                arena?.Shards(transform.position+Vector3.up*4,90);
                arena?.Puff(transform.position+Vector3.up*3,260,8);
                AttackImpactVfx.Shock(transform.position,10,SporeTint);
                rig.Model.gameObject.SetActive(false);
                var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
                if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,transform.position)<30)
                    view.Shake(.28f,.9f,local.transform.position-transform.position);
            }
        }

        // The death's growth: mushrooms on his body, crackling arcs, then the mycelium bloom on the floor.
        sealed class DeathBloom
        {
            sealed class Shroom { public Transform Node;public Vector3 Anchor;public float Born,Size,Fall;public bool Body; }
            sealed class Thread { public LineRenderer Line;public Vector3[] Points;public float Born,Speed,Width; }
            readonly Transform root,owner;
            readonly CibariusRig rig;
            readonly System.Collections.Generic.List<Shroom> shrooms=new System.Collections.Generic.List<Shroom>();
            readonly System.Collections.Generic.List<Thread> strands=new System.Collections.Generic.List<Thread>();
            readonly LineRenderer[] arcs=new LineRenderer[6];
            readonly Material capPurple,capGreen,stem,threads,spark;
            readonly Light flash;
            float nextArc,nextShroom;
            public bool Burst;
            readonly System.Random random=new System.Random(91);
            float R(float a,float b) => a+(float)random.NextDouble()*(b-a);

            public DeathBloom(Transform owner,CibariusRig rig)
            {
                this.owner=owner;this.rig=rig;
                root=new GameObject("Cibarius death bloom").transform;root.SetParent(owner,true);root.position=owner.position;
                capPurple=CosmicVisuals.Material(new Color(.58f,.32f,.78f));capPurple.SetColor("_EmissionColor",new Color(.25f,.08f,.4f));
                capGreen=CosmicVisuals.Material(new Color(.55f,.72f,.3f));capGreen.SetColor("_EmissionColor",new Color(.2f,.32f,.05f));
                stem=CosmicVisuals.Material(new Color(.86f,.8f,.7f));
                threads=new Material(Shader.Find("Sprites/Default"));spark=new Material(Shader.Find("Sprites/Default"));
                for(int i=0;i<arcs.Length;i++)
                {
                    var go=new GameObject("Death arc "+i);go.transform.SetParent(root,false);
                    var line=go.AddComponent<LineRenderer>();line.sharedMaterial=spark;line.useWorldSpace=true;line.positionCount=9;
                    line.numCapVertices=2;line.enabled=false;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    arcs[i]=line;
                }
                var light=new GameObject("Death light");light.transform.SetParent(root,false);light.transform.position=owner.position+Vector3.up*4;
                flash=light.AddComponent<Light>();flash.type=LightType.Point;flash.color=new Color(.75f,1,.55f);flash.range=22;flash.intensity=0;flash.shadows=LightShadows.None;
            }

            public Vector3 RandomBodyPoint()
            {
                int s=random.Next(3);float u=(float)random.NextDouble();
                switch(random.Next(4))
                {
                    case 0: return Vector3.Lerp(rig.FootOf(s),rig.HipOf(s),u)+Random.insideUnitSphere*.3f;
                    case 1: return owner.position+Vector3.up*R(3,6.8f)+Random.insideUnitSphere*1.1f;
                    case 2: return rig.BellCenter+Random.insideUnitSphere*.7f;
                    default: return owner.position+Vector3.up*R(6.2f,7.4f)+new Vector3(R(-1.8f,1.8f),0,R(-1.8f,1.8f));
                }
            }

            Shroom Mushroom(Vector3 at,float size,bool body,float born)
            {
                var node=new GameObject("Death mushroom").transform;node.SetParent(root,true);node.position=at;
                node.rotation=Quaternion.Euler(R(-25,25),R(0,360),R(-25,25));
                var stalk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);Object.Destroy(stalk.GetComponent<Collider>());
                stalk.transform.SetParent(node,false);stalk.transform.localPosition=Vector3.up*.3f;stalk.transform.localScale=new Vector3(.18f,.3f,.18f);
                stalk.GetComponent<Renderer>().sharedMaterial=stem;
                var cap=GameObject.CreatePrimitive(PrimitiveType.Sphere);Object.Destroy(cap.GetComponent<Collider>());
                cap.transform.SetParent(node,false);cap.transform.localPosition=Vector3.up*.62f;cap.transform.localScale=new Vector3(.75f,.32f,.75f);
                cap.GetComponent<Renderer>().sharedMaterial=random.NextDouble()<.65 ? capPurple : capGreen;
                node.localScale=Vector3.zero;
                var shroom=new Shroom{Node=node,Anchor=at,Born=born,Size=size,Body=body,Fall=R(5.8f,8.2f)};
                shrooms.Add(shroom);
                return shroom;
            }

            // A strand of mycelium crawling over the floor from near the centre, bending at random, sometimes forking.
            void Strand(Vector3 from,Vector3 direction,float length,float born,int depth)
            {
                int count=Mathf.Max(4,Mathf.RoundToInt(length/.45f));
                var points=new Vector3[count];
                Vector3 p=from,dir=direction;
                for(int i=0;i<count;i++)
                {
                    points[i]=Ground(p)+Vector3.up*(.08f+.12f*Mathf.PerlinNoise(p.x*.7f,p.z*.7f));
                    dir=Quaternion.AngleAxis(R(-38,38),Vector3.up)*dir;
                    p+=dir*.45f;
                    if(depth<2 && i>3 && random.NextDouble()<.06) Strand(p,Quaternion.AngleAxis(R(35,80)*(random.Next(2)==0 ? -1 : 1),Vector3.up)*dir,length*R(.35f,.6f),born+i*.45f/6.5f,depth+1);
                    if(random.NextDouble()<.05) Mushroom(points[i],R(.5f,1.1f),false,born+i*.45f/6.5f+.1f);
                }
                var go=new GameObject("Death mycelium");go.transform.SetParent(root,true);
                var line=go.AddComponent<LineRenderer>();line.sharedMaterial=threads;line.useWorldSpace=true;line.positionCount=1;
                line.numCornerVertices=2;line.numCapVertices=2;line.alignment=LineAlignment.View;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                float width=depth==0 ? R(.16f,.28f) : R(.07f,.14f);
                line.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.25f));
                strands.Add(new Thread{Line=line,Points=points,Born=born,Speed=R(5.5f,8),Width=width});
            }

            public void Tick(float t,float burstAt,float length,Arena arena,CibariusVisual visual)
            {
                float dt=Time.deltaTime;
                // Before the burst: arcs crackle over him and mushrooms overgrow him.
                if(t<burstAt)
                {
                    float k=Mathf.Clamp01(t/burstAt);
                    if(Time.time>=nextArc)
                    {
                        nextArc=Time.time+.045f;
                        for(int i=0;i<arcs.Length;i++)
                        {
                            var arc=arcs[i];arc.enabled=random.NextDouble()<.4f+.6f*k;
                            if(!arc.enabled) continue;
                            Vector3 a=RandomBodyPoint(),b=RandomBodyPoint();
                            for(int j=0;j<9;j++) arc.SetPosition(j,Vector3.Lerp(a,b,j/8f)+(j>0 && j<8 ? Random.insideUnitSphere*.45f : Vector3.zero));
                            Color c=Color.Lerp(new Color(.7f,1,.5f),Color.white,(float)random.NextDouble());
                            arc.startColor=arc.endColor=c;arc.widthMultiplier=R(.04f,.12f)*(1+k);
                        }
                    }
                    if(t>.8f && Time.time>=nextShroom)
                    {
                        nextShroom=Time.time+Mathf.Lerp(.09f,.025f,k);
                        Mushroom(RandomBodyPoint(),R(.35f,.95f),true,t);
                    }
                    flash.intensity=k*k*(2+2*Mathf.PerlinNoise(t*30,2));
                }
                else if(!Burst)
                {
                    foreach(var arc in arcs) arc.enabled=false;
                    flash.intensity=14;
                    // The bloom: strands in every direction, from just around where he stood.
                    int count=30;
                    for(int i=0;i<count;i++)
                    {
                        float a=i*Mathf.PI*2/count+R(-.12f,.12f);
                        Vector3 dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                        Strand(owner.position+dir*R(.4f,1.6f),dir,R(6,13),burstAt+R(0,.35f),0);
                    }
                    // His body mushrooms are flung off.
                    foreach(var shroom in shrooms) if(shroom.Body) { shroom.Fall=burstAt+R(.05f,.3f);shroom.Body=false;shroom.Anchor=Ground(shroom.Anchor+(shroom.Anchor-owner.position).normalized*R(1,4)); }
                }
                flash.intensity=Mathf.MoveTowards(flash.intensity,0,dt*(t<burstAt ? 0 : 12));

                foreach(var shroom in shrooms)
                {
                    if(!shroom.Node) continue;
                    float grow=Mathf.Clamp01((t-shroom.Born)/.45f);
                    float pop=grow<1 ? Mathf.Sin(grow*Mathf.PI*.5f)*(1+.25f*Mathf.Sin(grow*Mathf.PI)) : 1;
                    float crumble=Mathf.Clamp01((t-shroom.Fall)/1.2f);
                    if(t>=burstAt && shroom.Fall<burstAt+1 && t<shroom.Fall+.6f && t>=shroom.Fall)
                        shroom.Node.position=Vector3.Lerp(shroom.Node.position,shroom.Anchor,dt*6);
                    shroom.Node.localScale=Vector3.one*Mathf.Max(0,shroom.Size*pop*(1-crumble));
                    if(crumble>0 && crumble<1)
                    {
                        shroom.Node.position+=Vector3.down*dt*.4f;
                        if(arena!=null && random.NextDouble()<.25f) arena.Puff(shroom.Node.position,1,.6f);
                    }
                }
                foreach(var strand in strands)
                {
                    if(!strand.Line) continue;
                    float age=t-strand.Born;
                    if(age<0) { strand.Line.enabled=false;continue; }
                    strand.Line.enabled=true;
                    int shown=Mathf.Clamp(Mathf.CeilToInt(age*strand.Speed/.45f),1,strand.Points.Length);
                    if(strand.Line.positionCount!=shown) { strand.Line.positionCount=shown;for(int i=0;i<shown;i++) strand.Line.SetPosition(i,strand.Points[i]); }
                    // Then it crumbles: thins out, pales and sheds dust from the tip back.
                    float crumble=Mathf.Clamp01((t-(length-3.2f)-strand.Born*.1f)/2.4f);
                    float glow=Mathf.Clamp01(1.4f-age*.6f);
                    Color c=Color.Lerp(new Color(.9f,.86f,.98f,1),new Color(.62f,.86f,.42f,1),glow*.6f);
                    c.a=1-crumble;
                    strand.Line.startColor=strand.Line.endColor=c;
                    strand.Line.widthMultiplier=strand.Width*(1-crumble*.85f)*(1+.5f*Mathf.Clamp01(1-age*2));
                    if(crumble>0 && crumble<1 && arena!=null && random.NextDouble()<.3f)
                        arena.Puff(strand.Points[random.Next(strand.Points.Length)],1,.5f);
                }
                if(t>burstAt && t<burstAt+2.2f && arena!=null) arena.Puff(owner.position+Vector3.up*R(.3f,3),Mathf.RoundToInt(dt*90),3);
            }

            public void Destroy()
            {
                if(root) Object.Destroy(root.gameObject);
                foreach(var m in new[]{capPurple,capGreen,stem,threads,spark}) if(m) Object.Destroy(m);
            }
        }

        // ---- Synthesised sounds ----
        static AudioClip bell,thud;
        static AudioClip Bell => bell ? bell : bell=MakeBell();
        static AudioClip Thud => thud ? thud : thud=MakeThud();
        static AudioClip MakeBell()
        {
            const int rate=44100;const float length=3.4f,f0=174;
            int n=(int)(rate*length);var data=new float[n];
            // Inharmonic bell partials: ratio, gain, decay per second.
            float[,] partials={{.5f,.55f,.7f},{1,1,1.1f},{1.19f,.55f,1.6f},{1.5f,.42f,2.1f},{2,.5f,1.8f},{2.52f,.3f,2.9f},{2.66f,.26f,3.3f},{3.01f,.22f,4.2f},{4.1f,.13f,5.6f},{5.43f,.08f,7}};
            var random=new System.Random(17);
            float peak=0;
            for(int i=0;i<n;i++)
            {
                float t=i/(float)rate,v=0;
                for(int p=0;p<partials.GetLength(0);p++)
                {
                    float f=f0*partials[p,0];
                    v+=partials[p,1]*Mathf.Exp(-partials[p,2]*t)*Mathf.Sin(2*Mathf.PI*f*t+p*.7f)*(1+.04f*Mathf.Sin(2*Mathf.PI*(1.3f+p*.4f)*t));
                }
                v+=(float)(random.NextDouble()*2-1)*.9f*Mathf.Exp(-t*90);   // the strike
                v*=Mathf.Clamp01(t*400);
                data[i]=v;peak=Mathf.Max(peak,Mathf.Abs(v));
            }
            for(int i=0;i<n;i++) data[i]*=.8f/Mathf.Max(.001f,peak);
            var clip=AudioClip.Create("Cibarius bell",n,1,rate,false);clip.SetData(data,0);return clip;
        }
        static AudioClip MakeThud()
        {
            const int rate=44100;const float length=1.3f;
            int n=(int)(rate*length);var data=new float[n];
            var random=new System.Random(29);float low=0,peak=0,phase=0;
            for(int i=0;i<n;i++)
            {
                float t=i/(float)rate;
                float f=38+60*Mathf.Exp(-t*9);phase+=2*Mathf.PI*f/rate;
                low=Mathf.Lerp(low,(float)(random.NextDouble()*2-1),.04f);
                float v=Mathf.Sin(phase)*Mathf.Exp(-t*3.2f)+low*2.2f*Mathf.Exp(-t*7);
                v*=Mathf.Clamp01(t*300);
                data[i]=v;peak=Mathf.Max(peak,Mathf.Abs(v));
            }
            for(int i=0;i<n;i++) data[i]*=.85f/Mathf.Max(.001f,peak);
            var clip=AudioClip.Create("Cibarius thud",n,1,rate,false);clip.SetData(data,0);return clip;
        }

        // ---- The arena marks ----
        sealed class Arena
        {
            static Shader shader;
            readonly GameObject root;
            readonly Mark[] strips=new Mark[3],waves=new Mark[3],spores=new Mark[3],paths=new Mark[3],reflectors=new Mark[3];
            readonly Mark[,] notches=new Mark[3,2];
            readonly LineRenderer[] rings=new LineRenderer[3],beams=new LineRenderer[3];
            readonly Material[] lineMaterials=new Material[6];
            readonly ParticleSystem sporeDust,shards;
            readonly float[] sporeCarry=new float[3];
            readonly Vector3 center;
            readonly Vector3[] dirs=new Vector3[3];
            float fade=1,presence=1;

            sealed class Mark
            {
                public MeshRenderer Renderer;public Material Material;public Mesh Mesh;
                public void Set(Color tint,float glow,float pulse=-100,float veins=1)
                {
                    Renderer.enabled=tint.a>.003f || pulse>-50;
                    if(!Renderer.enabled) return;
                    Material.SetColor(TintId,tint);Material.SetFloat(GlowId,glow);Material.SetFloat(PulseId,pulse);Material.SetFloat(VeinsId,veins);
                }
            }
            static readonly int TintId=Shader.PropertyToID("_Tint"),GlowId=Shader.PropertyToID("_Glow"),PulseId=Shader.PropertyToID("_Pulse"),
                VeinsId=Shader.PropertyToID("_Veins"),PulseColorId=Shader.PropertyToID("_PulseColor");

            public Arena(Transform boss)
            {
                if(!shader) shader=Resources.Load<Shader>("Cibarius/CibariusGround");
                if(!shader) shader=Shader.Find("Astral/Cibarius/Ground");
                root=new GameObject("Cibarius arena");
                if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
                root.transform.position=Vector3.zero;root.transform.rotation=Quaternion.identity;
                center=boss.position;
                for(int i=0;i<3;i++)
                {
                    Vector3 d=CibariusArena.Direction(boss,i);dirs[i]=d;
                    Vector3 side=Vector3.Cross(Vector3.up,d);
                    strips[i]=Make("Strip "+i,Ribbon(center,d,CibariusArena.FootRadius,CibariusArena.ReflectorRadius,CibariusArena.StripWidth,.04f),2980,Amber);
                    spores[i]=Make("Spores "+i,Fan(center,d,CibariusArena.SporeInner,CibariusArena.SporeOuter,CibariusArena.SectorHalfAngle-2,.06f),2981,SporeTint);
                    waves[i]=Make("Wave "+i,Fan(center,d,CibariusArena.WaveStart,CibariusArena.ReflectorRadius+1,CibariusArena.SectorHalfAngle,.08f),2983,Danger);
                    paths[i]=Make("Path "+i,Ribbon(center,d,CibariusArena.SporeInner,CibariusArena.ReflectorRadius,CibariusArena.PathHalfWidth*2,.1f),2984,Clean);
                    Vector3 r=CibariusArena.Reflector(boss,i);
                    reflectors[i]=Make("Reflector "+i,Disc(r,CibariusArena.ReflectorReach,.12f),2985,Clean);
                    for(int n=0;n<2;n++)
                    {
                        Vector3 c=center+d*(CibariusArena.ReflectorRadius-3.1f-n*.8f);
                        notches[i,n]=Make("Notch "+i+"."+n,Ribbon(c-side*.9f,side,0,1.8f,.38f,.13f),2986,Amber);
                    }
                    rings[i]=CosmicVisuals.Line("Reflector ring "+i,root.transform,Pale,.07f);
                    rings[i].useWorldSpace=true;CosmicVisuals.Ring(rings[i],r+Vector3.up*.15f,CibariusArena.ReflectorReach);
                    beams[i]=CosmicVisuals.Line("Reflector beam "+i,root.transform,Amber,.22f);
                    beams[i].useWorldSpace=true;beams[i].SetPosition(0,r+Vector3.up*.1f);beams[i].SetPosition(1,r+Vector3.up*3.4f);
                    lineMaterials[i]=rings[i].material;lineMaterials[i+3]=beams[i].material;
                }
                sporeDust=Particles("Spore dust",-.04f,new Vector2(1.8f,3.4f),new Vector2(.07f,.2f),400);
                shards=Particles("Bell shards",1.3f,new Vector2(.7f,1.4f),new Vector2(.06f,.16f),160);
            }

            Mark Make(string name,Mesh mesh,int queue,Color pulseColor)
            {
                var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
                var m=shader ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
                m.renderQueue=queue;m.SetColor(PulseColorId,pulseColor);
                r.sharedMaterial=m;r.enabled=false;
                return new Mark{Renderer=r,Material=m,Mesh=mesh};
            }

            ParticleSystem Particles(string name,float gravity,Vector2 life,Vector2 size,int max)
            {
                var go=new GameObject(name);go.transform.SetParent(root.transform,false);
                var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.startLifetime=new ParticleSystem.MinMaxCurve(life.x,life.y);main.startSize=new ParticleSystem.MinMaxCurve(size.x,size.y);
                main.gravityModifier=gravity;main.maxParticles=max;main.startSpeed=0;
                var emission=ps.emission;emission.rateOverTime=0;
                var shape=ps.shape;shape.enabled=false;
                var col=ps.colorOverLifetime;col.enabled=true;
                var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.15f),new GradientAlphaKey(0,1)});
                col.color=g;
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial=CosmicVisuals.Particles;
                ps.Play();
                return ps;
            }
            static bool Reduced => AstralSession.Instance && AstralSession.Instance.ReducedEffects;

            public void Draw(AstralEnemy enemy,in CibariusState s,byte armed,double now,float[] reflectorFlash,float dt)
            {
                if(!root) return;
                float t=Time.time;
                bool series=s.Mode==CibariusMode.Ring;
                // While he walks the arena sleeps: the strips and reflectors only wake for a ring puzzle.
                bool puzzle=s.Mode!=CibariusMode.Roam && s.Mode!=CibariusMode.Gather;
                presence=Mathf.MoveTowards(presence,puzzle ? 1 : s.Mode==CibariusMode.Gather ? .55f : .12f,dt*1.5f);
                float show=fade*presence;
                // The waves run out in every direction: the front of the newest one still out.
                float front=-100;
                for(int w=0;w<2;w++)
                {
                    int sector=w==0 ? s.First : s.Second;
                    double strike=w==0 ? s.StrikeFirst : s.StrikeSecond;
                    if(sector>2 || strike<=0 || now<strike) continue;
                    double arrival=CibariusArena.Arrival(strike);
                    if(now>=arrival || s.Has((byte)(s.Returned|s.Missed),sector)) continue;
                    front=CibariusArena.WaveStart+(float)(now-strike)*CibariusArena.WaveSpeed;
                }
                for(int i=0;i<3;i++)
                {
                    // Which waves of the current series target this sector's reflector.
                    double strike=i==s.First ? s.StrikeFirst : i==s.Second && s.Second!=CibariusState.NoSector ? s.StrikeSecond : 0;
                    double arrival=strike>0 ? CibariusArena.Arrival(strike) : 0;
                    bool settled=s.Has((byte)(s.Returned|s.Missed),i);
                    float telegraph=0;
                    if(series && strike>0 && now<strike) telegraph=Mathf.Clamp01(1-(float)(strike-now)/3);

                    // Strip: mycelium, brighter while its stomp winds up, a golden pulse when a wave comes back.
                    float pulse=-100;
                    if(strike>0 && s.Has(s.Returned,i) && now>=arrival && now<arrival+CibariusArena.ReturnTravel+.4)
                        pulse=CibariusArena.ReflectorRadius-(float)(now-arrival)*CibariusArena.ReturnSpeed;
                    Color strip=Color.Lerp(Mycelium,new Color(1,.6f,.4f,.75f),telegraph);
                    strip.a*=show;
                    strips[i].Set(strip,.85f+telegraph*1.4f+.15f*Mathf.Sin(t*1.3f+i),pulse,1.2f);

                    // The outgoing wave: a band crossing every sector at once.
                    waves[i].Set(new Color(1,.4f,.2f,0),1,fade>.5f ? front : -100,0);

                    // Spores settle where a wave was missed and fade; at 25% they burst into two sectors.
                    float level=CibariusArena.SporeLevel(s,i,now)*fade;
                    spores[i].Set(new Color(SporeTint.r,SporeTint.g,SporeTint.b,level*.5f),.8f+.2f*Mathf.Sin(t*2+i),-100,1.6f);
                    if(level>.05f && !Reduced) EmitSpores(i,level,dt);

                    // The last puzzle: the returned wave cleared a path to the trunk.
                    bool clear=CibariusArena.PathClear(s,i,now);
                    float pathAlpha=clear ? Mathf.Clamp01((float)(now-s.PathAt)/.35f)*.55f*fade : 0;
                    paths[i].Set(new Color(Clean.r,Clean.g,Clean.b,pathAlpha),1.3f,-100,.25f);

                    // Reflector: pale at rest, amber when cocked, a strong inviting pulse while a wave heads for it.
                    bool cocked=(armed&(1<<i))!=0;
                    bool incoming=strike>0 && now<arrival && !settled && (series || now>=strike);
                    Color rc=cocked ? Amber : incoming ? Color.Lerp(Pale,Amber,.5f+.5f*Mathf.Sin(t*7)) : Pale;
                    float ra=cocked ? .8f : incoming ? .45f+.35f*Mathf.Abs(Mathf.Sin(t*6)) : .28f;
                    rc.a=Mathf.Clamp01(ra+reflectorFlash[i]*.4f)*show;
                    reflectors[i].Set(rc,(cocked ? 2 : incoming ? 1.6f : 1)+reflectorFlash[i]*3,-100,.4f);
                    var ringColor=cocked ? Amber : incoming ? Color.Lerp(Pale,Amber,.5f+.5f*Mathf.Sin(t*7)) : Pale;
                    ringColor.a=show;lineMaterials[i].color=ringColor*(cocked ? 1.4f : 1);
                    rings[i].enabled=show>.02f;
                    rings[i].widthMultiplier=incoming ? 1.6f+.6f*Mathf.Sin(t*7) : 1;
                    beams[i].enabled=(cocked || incoming || reflectorFlash[i]>.05f) && show>.05f;
                    if(beams[i].enabled)
                    {
                        var bc=Amber*(1+reflectorFlash[i]*2);bc.a=show*(cocked ? 1 : .55f+.45f*Mathf.Abs(Mathf.Sin(t*6)));
                        lineMaterials[i+3].color=bc;beams[i].widthMultiplier=.6f+reflectorFlash[i]*1.6f+.1f*Mathf.Sin(t*9);
                    }

                    // At 50%: one notch marks the first stomp of the series, two the second.
                    int count=s.Phase==2 && series ? (i==s.First ? 1 : i==s.Second ? 2 : 0) : 0;
                    if(count>0 && strike>0 && now>=arrival) count=0;
                    for(int n=0;n<2;n++)
                    {
                        float a=n<count ? (.7f+.3f*Mathf.Sin(t*5-n))*show : 0;
                        notches[i,n].Set(new Color(1,.62f,.32f,a),1.8f,-100,0);
                    }
                }
            }

            void EmitSpores(int sector,float level,float dt)
            {
                sporeCarry[sector]+=level*22*dt;
                int count=(int)sporeCarry[sector];sporeCarry[sector]-=count;
                for(int k=0;k<count;k++) EmitInSector(sporeDust,sector,new Vector3(0,Random.Range(.25f,.7f),0),SporeTint,1);
            }
            void EmitInSector(ParticleSystem ps,int sector,Vector3 velocity,Color color,float sizeScale)
            {
                float r=Mathf.Lerp(CibariusArena.SporeInner,CibariusArena.SporeOuter,Mathf.Sqrt(Random.value));
                float a=Random.Range(-CibariusArena.SectorHalfAngle,CibariusArena.SectorHalfAngle)*.95f;
                Vector3 p=center+Quaternion.AngleAxis(a,Vector3.up)*dirs[sector]*r;
                p=SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,.15f) : p;
                var e=new ParticleSystem.EmitParams{position=p,velocity=velocity+Random.insideUnitSphere*.25f,startColor=color,startSize=Random.Range(.07f,.2f)*sizeScale};
                ps.Emit(e,1);
            }
            public void SporeBurst(Transform boss,int sector)
            {
                if(!root || Reduced) return;
                for(int k=0;k<70;k++) EmitInSector(sporeDust,sector,new Vector3(0,Random.Range(1.2f,3f),0)+dirs[sector]*Random.Range(.5f,2f),SporeTint,1.6f);
            }
            public void Puff(Vector3 at,int count,float speed)
            {
                if(!root || Reduced) return;
                for(int k=0;k<count;k++)
                {
                    Vector3 v=Random.insideUnitSphere*speed;v.y=Mathf.Abs(v.y)*.6f+.4f;
                    sporeDust.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*1.5f,velocity=v,startColor=Color.Lerp(SporeTint,Pale,Random.value),startSize=Random.Range(.1f,.28f)},1);
                }
            }
            public void Shards(Vector3 at,int count)
            {
                if(!root || Reduced) return;
                for(int k=0;k<count;k++)
                {
                    Vector3 v=Random.insideUnitSphere*4;v.y=Mathf.Abs(v.y)+1.5f;
                    shards.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*.5f,velocity=v,startColor=Color.Lerp(Amber,Color.white,Random.value*.4f),startSize=Random.Range(.06f,.16f)},1);
                }
            }
            public void Fade(float value) { fade=Mathf.Clamp01(value);if(fade<=.001f && root) foreach(var r in root.GetComponentsInChildren<Renderer>()) if(!(r is ParticleSystemRenderer)) r.enabled=false; }

            public void Destroy()
            {
                if(!root) return;
                foreach(var m in root.GetComponentsInChildren<MeshFilter>()) if(m.sharedMesh) Object.Destroy(m.sharedMesh);
                foreach(var r in root.GetComponentsInChildren<Renderer>()) if(!(r is ParticleSystemRenderer) && r.sharedMaterial) Object.Destroy(r.sharedMaterial);
                Object.Destroy(root);
            }

            // Ground meshes in world space; uv.x runs in metres from the trunk (or along the mark), uv.y across.
            static Vector3 Ground(Vector3 p,float lift) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,lift) : p+Vector3.up*lift;
            static Mesh Ribbon(Vector3 origin,Vector3 dir,float from,float to,float width,float lift)
            {
                int n=Mathf.Max(2,Mathf.CeilToInt((to-from)/.5f)+1);
                var v=new Vector3[n*2];var uv=new Vector2[n*2];var c=new Color[n*2];var tri=new int[(n-1)*6];
                Vector3 side=Vector3.Cross(Vector3.up,dir).normalized;
                for(int i=0;i<n;i++)
                {
                    float r=Mathf.Lerp(from,to,i/(float)(n-1));
                    for(int j=0;j<2;j++)
                    {
                        v[i*2+j]=Ground(origin+dir*r+side*((j-.5f)*width),lift);
                        uv[i*2+j]=new Vector2(r,j);c[i*2+j]=Color.white;
                    }
                    if(i<n-1) { int b=i*2,o=i*6;tri[o]=b;tri[o+1]=b+2;tri[o+2]=b+1;tri[o+3]=b+1;tri[o+4]=b+2;tri[o+5]=b+3; }
                }
                return Build("Cibarius ribbon",v,uv,c,tri);
            }
            static Mesh Fan(Vector3 center,Vector3 dir,float inner,float outer,float halfAngle,float lift)
            {
                const int rings=16,arcs=22;
                var v=new Vector3[(rings+1)*(arcs+1)];var uv=new Vector2[v.Length];var c=new Color[v.Length];var tri=new int[rings*arcs*6];
                for(int i=0;i<=rings;i++) for(int j=0;j<=arcs;j++)
                {
                    float r=Mathf.Lerp(inner,outer,i/(float)rings),a=Mathf.Lerp(-halfAngle,halfAngle,j/(float)arcs);
                    int k=i*(arcs+1)+j;
                    v[k]=Ground(center+Quaternion.AngleAxis(a,Vector3.up)*dir*r,lift);
                    uv[k]=new Vector2(r,j/(float)arcs);c[k]=Color.white;
                }
                int o=0;
                for(int i=0;i<rings;i++) for(int j=0;j<arcs;j++)
                {
                    int a=i*(arcs+1)+j,b=a+arcs+1;
                    tri[o++]=a;tri[o++]=b;tri[o++]=a+1;tri[o++]=a+1;tri[o++]=b;tri[o++]=b+1;
                }
                return Build("Cibarius fan",v,uv,c,tri);
            }
            static Mesh Disc(Vector3 center,float radius,float lift)
            {
                const int rings=5,arcs=28;
                var v=new Vector3[(rings+1)*(arcs+1)];var uv=new Vector2[v.Length];var c=new Color[v.Length];var tri=new int[rings*arcs*6];
                for(int i=0;i<=rings;i++) for(int j=0;j<=arcs;j++)
                {
                    float r=radius*i/rings,a=j/(float)arcs*Mathf.PI*2;
                    int k=i*(arcs+1)+j;
                    v[k]=Ground(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r,lift);
                    uv[k]=new Vector2(r,.5f+.5f*r/radius);c[k]=Color.white;
                }
                int o=0;
                for(int i=0;i<rings;i++) for(int j=0;j<arcs;j++)
                {
                    int a=i*(arcs+1)+j,b=a+arcs+1;
                    tri[o++]=a;tri[o++]=a+1;tri[o++]=b;tri[o++]=a+1;tri[o++]=b+1;tri[o++]=b;
                }
                return Build("Cibarius disc",v,uv,c,tri);
            }
            static Mesh Build(string name,Vector3[] v,Vector2[] uv,Color[] c,int[] tri)
            {
                var m=new Mesh{name=name};m.vertices=v;m.uv=uv;m.colors=c;m.triangles=tri;m.RecalculateBounds();return m;
            }
        }
    }
}
