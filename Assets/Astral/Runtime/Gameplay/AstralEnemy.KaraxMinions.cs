using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Karax's minions. Their poses read the shared attack state (Attack: windup, executing, recovery):
    //   hound (comet)          - runs down whoever carries particles; from phase 3 it cuts carriers off on the way to
    //                            the planet they need; a short lunge bite, from phase 3 two in a row.
    //   shield bearer (ring)   - from phase 2 stands across the approach to the next planet of the melody, facing the
    //                            nearest hero behind its shield claw (the front takes almost nothing); a sweep of the
    //                            claw leaves its side open for a while. From phase 2 it also charges from afar.
    //   crystal bearer (abyss) - keeps its distance, spits crystal shards and grows crystals on the floor that draw in
    //                            the particles lying near them (from phase 3 it grows them right where particles lie, and spits a fan).
    //   crystal                - stands still; ordinary hits break it and give its particles back (KaraxArena). From phase 3 it
    //                            ripens and bursts, with a warning, unless it is broken in time.
    public sealed partial class AstralEnemy
    {
        internal bool karaxDismissed;
        internal ulong karaxCrystalOwner;
        double minionNextAttack,minionNextPlant,minionNextSpit,minionStrafeAt;
        float minionStrafe=1;
        readonly System.Collections.Generic.HashSet<ulong> minionStruck=new System.Collections.Generic.HashSet<ulong>();
        public const float HoundSpeed=6.4f,ShieldSpeed=3.4f,BearerSpeed=3.8f,HoundLunge=.3f,ShieldGuardShare=.12f;
        public const float RushTime=.55f,RushLength=8.5f,RushHalf=1.25f,CrystalAge=8,CrystalWarn=1.7f,CrystalBurst=3.4f;
        double crystalSince;

        void TickKaraxKind()
        {
            if(IsKarax) { TickKarax();return; }
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value)) { ClearPlanetControl();CancelAttack();return; }
            TickDecay(Time.time);
            if(!IsSpawned || Health.Value<=0 || Spawning) return;
            if(Spec.Archetype==EnemyArchetype.KaraxCrystal) { TickCrystal();return; }
            if(TickPlanetControl() || Time.time<hammerStunUntil) return;
            var boss=KaraxBoss;
            switch(Spec.Archetype)
            {
                case EnemyArchetype.KaraxHound: TickHound(boss);break;
                case EnemyArchetype.KaraxShield: TickShieldBearer(boss);break;
                case EnemyArchetype.KaraxCrystalbearer: TickCrystalBearer(boss);break;
            }
        }

        AstralPlayer[] MinionPlayers()
        {
            int room=HomeZone.Value;var world=SectorWorld.Instance;
            return RunDirector.Players.Where(p=>p && p.Health.Value>0 && (room<0 || world.RoomAt(p.transform.position)==room || world.EncounterRoomAt(p.transform.position)==room)).ToArray();
        }
        AstralPlayer NearestPlayer(AstralPlayer[] players)
        {
            AstralPlayer best=null;float d=float.MaxValue;
            foreach(var p in players) { float k=FlatDistance(p.transform.position,transform.position);if(k<d) { d=k;best=p; } }
            return best;
        }
        static int BossPhase(AstralEnemy boss) => boss ? Mathf.Max(1,(int)boss.Karax.Value.Phase) : 1;

        // A step toward a goal, kept off the other minions, turning toward a facing.
        void MinionStep(Vector3 goal,float speed,Vector3 face,float turn)
        {
            if(face.sqrMagnitude>.01f) TurnToward(face,turn);
            Vector3 d=Flat(goal-transform.position);
            Vector3 push=Vector3.zero;
            foreach(var e in Live)
            {
                if(!e || e==this || !e.IsSpawned || !e.IsKaraxSummon) continue;
                Vector3 o=Flat(transform.position-e.transform.position);float m=o.magnitude;
                if(m<1.7f && m>.01f) push+=o/m*(1.7f-m);
            }
            Vector3 v=(d.magnitude>.15f ? d.normalized : Vector3.zero)+push*.8f;
            if(v.sqrMagnitude<.0004f) return;
            Vector3 step=Vector3.ClampMagnitude(v,1)*speed*MoveSpeedFactor*Time.deltaTime;
            if(d.magnitude<.15f && push.sqrMagnitude<.0001f) return;
            Vector3 next=SectorWorld.Instance.ReachablePoint(transform.position,transform.position+step,controller.radius+.05f);
            Move(Flat(next-transform.position));
        }

        Vector3 NeededProjection(AstralEnemy boss,out bool known)
        {
            known=false;
            if(!boss) return transform.position;
            var s=boss.Karax.Value;
            int next=s.Song.Next();
            if(s.Mode!=KaraxMode.Gather || next<0) return transform.position;
            known=true;
            return KaraxArena.Projection(s,next,Now);
        }

        // ------------------------------------------------------------------ hound
        void TickHound(AstralEnemy boss)
        {
            double now=Now;var st=Attack.Value;
            if(st.Phase==EnemyAttackPhase.Windup)
            {
                TurnToward(st.Point-transform.position,540);
                if(now>=st.At) { st.Phase=EnemyAttackPhase.Executing;st.At=now;st.Origin=transform.position;Attack.Value=st;minionStruck.Clear();EnemySoundClientRpc(GameSound.EnemyStrike,transform.position,audioTarget); }
                return;
            }
            if(st.Phase==EnemyAttackPhase.Executing)
            {
                float t=Mathf.Clamp01((float)(now-st.At)/HoundLunge);
                Vector3 want=Vector3.Lerp(st.Origin,st.Point,1-(1-t)*(1-t));
                Vector3 next=SectorWorld.Instance.ReachablePoint(transform.position,want,controller.radius+.05f);
                Move(Flat(next-transform.position));
                foreach(var p in RunDirector.Players)
                {
                    if(!p || p.Health.Value<=0 || minionStruck.Contains(p.NetworkObjectId)) continue;
                    if(FlatDistance(p.transform.position,transform.position)>1.35f || Mathf.Abs(p.transform.position.y-transform.position.y)>1.8f) continue;
                    minionStruck.Add(p.NetworkObjectId);p.ReceiveDamage(AttackDamage,transform.position);
                }
                if(t>=1 && st.Variant==0 && BossPhase(boss)>=3 && NearestPlayer(MinionPlayers()) is AstralPlayer again && again)
                {
                    // The second bite of the row: shown again, shorter.
                    ObserveTarget(again);
                    Vector3 aim=transform.position+Vector3.ClampMagnitude(Flat(PredictedFooting(again.transform.position,Forecast(again,.4f))-transform.position),4.2f);
                    Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=SectorWorld.Instance.SurfacePoint(aim),
                        Direction=Flat(aim-transform.position).normalized,At=now+.42,Variant=1};
                    return;
                }
                if(t>=1) { st.Phase=EnemyAttackPhase.Recovery;st.At=now+.95;Attack.Value=st;RunDirector.Instance.Attacks.Release(NetworkObjectId,now); }
                return;
            }
            if(st.Phase==EnemyAttackPhase.Recovery && now<st.At) return;
            var players=MinionPlayers();
            if(players.Length==0) return;
            int phase=BossPhase(boss);
            // Whoever carries the most particles draws it (strongly from phase 3).
            float bias=phase>=3 ? 2.4f : .8f;
            AstralPlayer target=null;float best=float.MaxValue;
            foreach(var p in players)
            {
                var c=KaraxCarry.Unpack(p.KaraxLoad.Value);
                float score=FlatDistance(p.transform.position,transform.position)-bias*(c.Count+(c.Activator ? 5 : 0));
                if(score<best) { best=score;target=p; }
            }
            ObserveTarget(target);
            float d=FlatDistance(target.transform.position,transform.position);
            if(d<3.6f && now>=minionNextAttack && RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,now,1.8))
            {
                Vector3 aim=PredictedFooting(target.transform.position,Forecast(target,.5f));
                aim=transform.position+Vector3.ClampMagnitude(Flat(aim-transform.position),4.2f);
                audioTarget=target.OwnerClientId;
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=SectorWorld.Instance.SurfacePoint(aim),
                    Direction=Flat(aim-transform.position).normalized,At=now+.5};
                minionNextAttack=now+2.2;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position,target.OwnerClientId);
                return;
            }
            Vector3 goal=target.transform.position;
            var carry=KaraxCarry.Unpack(target.KaraxLoad.Value);
            if(phase>=3 && (carry.Activator || carry.Count>0) && d>4.5f)
            {
                // Cut the carrier off on the way to the planet it needs.
                Vector3 projection=NeededProjection(boss,out bool known);
                if(known) goal=Vector3.Lerp(target.transform.position,projection,.4f);
            }
            MinionStep(goal,HoundSpeed,goal-transform.position,420);
        }

        // ------------------------------------------------------------------ shield bearer
        bool ShieldOpen => Attack.Value.Phase==EnemyAttackPhase.Recovery && Now<Attack.Value.At;
        // The shield claw turns away most of a hit from the front, unless its side is open after a sweep.
        bool KaraxShieldGuards(AstralPlayer source,Vector3? origin)
        {
            if(Spec.Archetype!=EnemyArchetype.KaraxShield || ShieldOpen || Attack.Value.Phase==EnemyAttackPhase.Executing) return false;
            Vector3 from=origin ?? (source ? source.transform.position : transform.position-transform.forward);
            Vector3 d=Flat(from-transform.position);
            return d.sqrMagnitude>.01f && Vector3.Dot(transform.forward,d.normalized)>.25f;
        }

        void TickShieldBearer(AstralEnemy boss)
        {
            double now=Now;var st=Attack.Value;
            if(st.Phase==EnemyAttackPhase.Executing)
            {
                float t=Mathf.Clamp01((float)(now-st.At)/RushTime);
                Vector3 want=Vector3.Lerp(st.Origin,st.Point,t*t*(3-2*t));
                Move(Flat(SectorWorld.Instance.ReachablePoint(transform.position,want,controller.radius+.05f)-transform.position));
                foreach(var p in RunDirector.Players)
                {
                    if(!p || p.Health.Value<=0 || minionStruck.Contains(p.NetworkObjectId)) continue;
                    if(FlatDistance(p.transform.position,transform.position)>RushHalf+.35f || Mathf.Abs(p.transform.position.y-transform.position.y)>1.8f) continue;
                    minionStruck.Add(p.NetworkObjectId);p.ReceiveDamage(AttackDamage*1.2f,transform.position);
                }
                if(t>=1) { st.Phase=EnemyAttackPhase.Recovery;st.At=now+2.2;Attack.Value=st;RunDirector.Instance.Attacks.Release(NetworkObjectId,now); }
                return;
            }
            if(st.Phase==EnemyAttackPhase.Windup)
            {
                TurnToward(st.Direction,160);
                if(now>=st.At && st.Variant==1)
                {
                    st.Phase=EnemyAttackPhase.Executing;st.At=now;st.Origin=transform.position;Attack.Value=st;minionStruck.Clear();
                    EnemySoundClientRpc(GameSound.EnemyStrike,transform.position,audioTarget);
                    return;
                }
                if(now>=st.At)
                {
                    Hazard(new EnemyHazard{Kind=HazardKind.Cone,Origin=transform.position+Vector3.up*.8f,Direction=transform.forward,At=now,Duration=.35f,Radius=3.9f,Speed=115,Damage=AttackDamage});
                    st.Phase=EnemyAttackPhase.Recovery;st.At=now+1.8;Attack.Value=st;
                    RunDirector.Instance.Attacks.Release(NetworkObjectId,now);
                    EnemySoundClientRpc(GameSound.EnemyStrike,transform.position,audioTarget);
                }
                return;
            }
            if(ShieldOpen) return;
            var players=MinionPlayers();
            var target=NearestPlayer(players);
            if(!target) return;
            Vector3 toHero=Flat(target.transform.position-transform.position);
            float d=toHero.magnitude;
            if(d<3.9f && Vector3.Angle(transform.forward,toHero)<70 && now>=minionNextAttack &&
               RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,now,2.2))
            {
                audioTarget=target.OwnerClientId;
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=target.transform.position,Direction=toHero.normalized,At=now+.85};
                minionNextAttack=now+3.3;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position,target.OwnerClientId);
                return;
            }
            if(BossPhase(boss)>=2 && d>5 && d<RushLength+1 && now>=minionNextPlant && now>=minionNextAttack && Vector3.Angle(transform.forward,toHero)<50 &&
               RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,now,2.4))
            {
                // A charge behind the shield: a strip shows its way, the side opens after it.
                audioTarget=target.OwnerClientId;
                Vector3 end=SectorWorld.Instance.ReachablePoint(transform.position,transform.position+toHero/d*RushLength,controller.radius+.05f);
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=SectorWorld.Instance.SurfacePoint(end),
                    Direction=toHero/d,At=now+1,Variant=1};
                minionNextPlant=now+8;minionNextAttack=now+4;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position,target.OwnerClientId);
                return;
            }
            Vector3 goal=target.transform.position-(d>.1f ? toHero/d : transform.forward)*2.6f;
            if(BossPhase(boss)>=2)
            {
                // Stand across the approach to the next planet, between it and the hero.
                Vector3 projection=NeededProjection(boss,out bool known);
                if(known)
                {
                    Vector3 fromPlanet=Flat(target.transform.position-projection);
                    float span=fromPlanet.magnitude;
                    if(span>1.5f) goal=projection+fromPlanet/span*Mathf.Min(span*.55f,3.2f);
                }
            }
            MinionStep(goal,ShieldSpeed,toHero,110);
        }

        // ------------------------------------------------------------------ crystal bearer
        void TickCrystalBearer(AstralEnemy boss)
        {
            double now=Now;var st=Attack.Value;
            if(st.Phase==EnemyAttackPhase.Windup)
            {
                if(st.Variant==1)
                {
                    if(now>=st.At)
                    {
                        var crystal=SpawnKaraxSummon(EnemyArchetype.KaraxCrystal,st.Point,Quaternion.Euler(0,Random.Range(0,360),0),HomeZone.Value);
                        if(crystal) crystal.karaxCrystalOwner=NetworkObjectId;
                        st.Phase=EnemyAttackPhase.Recovery;st.At=now+.6;Attack.Value=st;
                        minionNextPlant=now+(BossPhase(boss)>=3 ? 5 : 7.5);
                    }
                    return;
                }
                TurnToward(st.Point-transform.position,360);
                if(now>=st.At)
                {
                    Vector3 origin=transform.position+Vector3.up*1.1f;
                    Vector3 way=(st.Point+Vector3.up*.9f)-origin;
                    int fan=BossPhase(boss)>=3 ? 1 : 0;
                    for(int i=-fan;i<=fan;i++) Bolt(origin,Quaternion.AngleAxis(i*15,Vector3.up)*way,now,13,.35f,16,AttackDamage);
                    st.Phase=EnemyAttackPhase.Recovery;st.At=now+.7;Attack.Value=st;
                    RunDirector.Instance.Attacks.Release(NetworkObjectId,now);
                }
                return;
            }
            if(st.Phase==EnemyAttackPhase.Recovery && now<st.At) return;
            var players=MinionPlayers();
            var target=NearestPlayer(players);
            int phase=BossPhase(boss);
            // Grow a crystal: near the particles on the floor (from phase 3 right on them), else somewhere open.
            int own=0,total=0;
            foreach(var e in Live)
            {
                if(!e || !e.IsSpawned || e.Health.Value<=0 || e.Spec.Archetype!=EnemyArchetype.KaraxCrystal) continue;
                total++;if(e.karaxCrystalOwner==NetworkObjectId) own++;
            }
            if(now>=minionNextPlant && own<2 && total<2+phase && boss && boss.Karax.Value.Mode==KaraxMode.Gather)
            {
                Vector3 spot=CrystalSpot(boss,phase);
                if(FlatDistance(spot,transform.position)<2.2f)
                {
                    Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=spot,Direction=transform.forward,At=now+1.1,Variant=1};
                    return;
                }
                MinionStep(spot,BearerSpeed,spot-transform.position,300);
                return;
            }
            if(!target) return;
            ObserveTarget(target);
            Vector3 toHero=Flat(target.transform.position-transform.position);float d=toHero.magnitude;
            if(d<15 && now>=minionNextSpit && !Physics.Linecast(transform.position+Vector3.up*1.1f,target.transform.position+Vector3.up*.9f,WorldMask,QueryTriggerInteraction.Ignore) &&
               RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,now,1.4))
            {
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=PredictedFooting(target.transform.position,Forecast(target,1.2f)),
                    Direction=toHero.normalized,At=now+.6};
                minionNextSpit=now+3.8;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position,target.OwnerClientId);
                return;
            }
            if(now>=minionStrafeAt) { minionStrafe=Random.value<.5f ? -1 : 1;minionStrafeAt=now+2+Random.value*2; }
            Vector3 away=d>.1f ? -toHero/d : transform.forward;
            Vector3 goal=d<7 ? transform.position+away*3 : d>11 ? target.transform.position-toHero.normalized*9 :
                transform.position+Vector3.Cross(Vector3.up,toHero.normalized)*minionStrafe*2;
            MinionStep(goal,BearerSpeed,toHero,200);
        }

        // ------------------------------------------------------------------ crystal
        void TickCrystal()
        {
            double now=Now;var st=Attack.Value;
            if(crystalSince==0) crystalSince=now;
            if(st.Phase==EnemyAttackPhase.Windup)
            {
                if(now<st.At) return;
                foreach(var p in RunDirector.Players)
                    if(p && p.Health.Value>0 && FlatDistance(p.transform.position,transform.position)<=CrystalBurst && Mathf.Abs(p.transform.position.y-transform.position.y)<2.4f)
                        p.ReceiveDamage(18,transform.position);
                Die(Vector3.zero);
                return;
            }
            var boss=KaraxBoss;
            if(!boss || BossPhase(boss)<3 || boss.Karax.Value.Mode!=KaraxMode.Gather || now<crystalSince+CrystalAge) return;
            Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=transform.position,Point=transform.position,Direction=transform.forward,At=now+CrystalWarn};
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position,ulong.MaxValue);
        }

        Vector3 CrystalSpot(AstralEnemy boss,int phase)
        {
            var s=boss.Karax.Value;
            Vector3 best=transform.position;float bestScore=float.MaxValue;bool any=false;
            if(boss.KaraxMotes!=null)
                foreach(var m in boss.KaraxMotes)
                {
                    if(m.State!=KaraxMote.Loose) continue;
                    float score=FlatDistance(m.To,transform.position);
                    if(score<bestScore) { bestScore=score;best=m.To;any=true; }
                }
            var world=SectorWorld.Instance;
            if(any)
            {
                // Beside the particles (phase 3+: on top of them), never on a planet's projection.
                Vector3 side=phase>=3 ? Vector3.zero : Flat(transform.position-best).normalized*1.8f;
                Vector3 p=world.FindOpenPoint(HomeZone.Value,best+side,.6f);
                return p;
            }
            float a=(float)(NetworkObjectId%7)*.9f+(float)(Now%60)*.05f;
            Vector3 wanted=s.Center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*Mathf.Lerp(4,s.Radius-4,.5f);
            return world.FindOpenPoint(HomeZone.Value,wanted,.6f);
        }
    }
}
