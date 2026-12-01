using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Second attacks. Every archetype has one, on its own cooldown, used only after at least one main attack
    // since the last (so the two alternate). They share the attack lease and the windup/recovery phases of
    // the main state machine (Attack.Variant != 0 marks them) and fire EnemyHazards when the windup ends.
    // Also: the infected beetle's main shot (a fan of three acid darts) and the mushroom eye's spore cloud.
    public sealed partial class AstralEnemy
    {
        const float BeetleDartSpeed=15,BeetleDartSpread=13;
        double variantReadyAt;
        bool mainSinceVariant;

        void ResetVariants()
        {
            variantReadyAt=Now+SpawnGrace+3+(NetworkObjectId%7)*.45;
            mainSinceVariant=false;
        }

        // ------------------------------------------------------------------ hazards
        void Hazard(EnemyHazard hazard)
        {
            hazard.Style=(byte)Spec.Archetype;
            EnemyHazards.Add(hazard);
            HazardClientRpc(hazard);
        }
        [ClientRpc] void HazardClientRpc(EnemyHazard hazard) => EnemyHazardVfx.Play(hazard);

        void Bolt(Vector3 origin,Vector3 direction,double at,float speed,float radius,float range,float damage,float splash=0)
        {
            if(direction.sqrMagnitude<1e-4f) return;
            Hazard(new EnemyHazard{Kind=HazardKind.Bolt,Origin=origin,Direction=direction.normalized,At=at,Speed=speed,Radius=radius,
                Duration=range/Mathf.Max(.1f,speed),Damage=damage,Splash=splash});
        }
        // A point on a prop (from PredictedFooting) stays on the prop; anything else lands on the ground.
        static Vector3 HazardFooting(Vector3 point)
        {
            var world=SectorWorld.Instance;
            return point.y>world.HeightAt(point)+.3f ? point : world.SurfacePoint(point);
        }
        void Blast(Vector3 point,double at,float delay,float radius,float damage)
            => Hazard(new EnemyHazard{Kind=HazardKind.Blast,Origin=HazardFooting(point),At=at,Delay=delay,Radius=radius,Damage=damage});

        Vector3 Muzzle(Vector3 toward)
        {
            Vector3 flat=Flat(toward-CombatCenter);
            return CombatCenter+(flat.sqrMagnitude>.01f ? flat.normalized : transform.forward)*Spec.BodySize*(Boss.Value ? .6f : .4f);
        }

        // ------------------------------------------------------------------ beetle main: three darts
        void FireBeetleVolley(EnemyAttackState state)
        {
            Vector3 aim=state.Point+Vector3.up*.9f;
            Vector3 origin=Muzzle(aim);
            Vector3 forward=aim-origin;
            if(forward.sqrMagnitude<.01f) forward=transform.forward;
            for(int i=-1;i<=1;i++)
            {
                Vector3 direction=Quaternion.AngleAxis(i*BeetleDartSpread,Vector3.up)*forward;
                Bolt(origin,direction,Now,BeetleDartSpeed,.28f,Spec.Reach+3,AttackDamage*.6f);
            }
        }

        // ------------------------------------------------------------------ mushroom main: lingering spores
        void SporeCloud(Vector3 point)
        {
            Hazard(new EnemyHazard{Kind=HazardKind.Cloud,Origin=SectorWorld.Instance.SurfacePoint(point),At=Now,
                Duration=4,Delay=.5f,Radius=Spec.AreaRadius*1.05f,Damage=AttackDamage*.15f});
        }

        // ------------------------------------------------------------------ second attacks
        float VariantRange => Spec.Archetype switch
        {
            EnemyArchetype.Legacy => 5.5f,
            EnemyArchetype.InfectedWyrm => 6.5f,
            EnemyArchetype.EnergyCube => 9,
            EnemyArchetype.StarSlime => 11,
            EnemyArchetype.DrillWorm => 11,
            _ => Mathf.Max(8,Spec.Reach)
        };
        // Straight shots need a clear line; ground eruptions and lobs do not.
        bool VariantNeedsSight => Spec.Archetype switch
        {
            EnemyArchetype.FlyingStar or EnemyArchetype.CleanerCrab or EnemyArchetype.CoilRobot or EnemyArchetype.InfectedWyrm => true,
            _ => false
        };
        float VariantWindup => Mathf.Max(MinimumWindup+.15f,EffectiveWindup*1.15f);
        float VariantCooldown => Spec.Archetype==EnemyArchetype.Legacy ? 6 : 7.5f;

        bool TryVariant(AstralPlayer target,float distance)
        {
            if(Now<variantReadyAt || HasDistributedBody || TrainingTarget.Value) return false;
            // Against a hero on a prop the second attack is the answer: no alternation, and only one that reaches up.
            bool perched=PerchedAbove(target);
            if(perched ? !VariantReachesPerch : !mainSinceVariant) return false;
            if(distance>VariantRange || !HasAimHistory()) return false;
            if(Spec.Archetype==EnemyArchetype.StarSlime && distance<3.5f) return false;
            if(VariantNeedsSight && Physics.Linecast(CombatCenter,target.transform.position+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore)) return false;
            float windup=VariantWindup;
            bool shell=Spec.Archetype==EnemyArchetype.CleanerCrab;
            if(shell) windup=Mathf.Max(windup,ShellWindup);
            if(!RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,Now,windup+(shell ? ShellDuration+.4f : 1.2f))) return false;
            var plan=VariantAim(target,new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Variant=1,Origin=transform.position,At=Now+windup});
            SetStrikeWarning(plan,target);
            groundVelocity=Vector3.zero;recoilRemaining=0;struck.Clear();
            variantReadyAt=Now+windup+(shell ? ShellDuration : 0)+VariantCooldown*(perched ? .55f : 1)+(NetworkObjectId%5)*.3;
            mainSinceVariant=false;
            return true;
        }

        EnemyAttackState VariantAim(AstralPlayer target,EnemyAttackState state)
        {
            float lead=Mathf.Max(0,(float)(state.At-Now));
            Vector3 point=PredictedFooting(target.transform.position,Forecast(target,lead));
            Vector3 direction=Flat(point-transform.position);
            state.Point=point;
            state.Direction=direction.sqrMagnitude>.01f ? direction.normalized : transform.forward;
            return state;
        }

        void TickVariant(EnemyAttackState state)
        {
            if(state.Variant==LeapVariant) { TickLeap(state);return; }
            if(state.Phase==EnemyAttackPhase.Executing && Spec.Archetype==EnemyArchetype.CleanerCrab) { TickShell(state);return; }
            if(state.Phase!=EnemyAttackPhase.Windup) { Recover();return; }
            if(windupTarget && windupTarget.IsSpawned && windupTarget.Health.Value>0 && Now<state.At-AimLockLead)
            {
                ObserveTarget(windupTarget);
                ApplyStrikeAim(VariantAim(windupTarget,state));
                state=Attack.Value;
            }
            if(Now>=state.At) ExecuteVariant(state);
        }

        void ExecuteVariant(EnemyAttackState s)
        {
            EnemySoundClientRpc(GameSound.EnemyStrike,s.Origin,audioTarget);
            float damage=AttackDamage;
            var world=SectorWorld.Instance;
            Vector3 aim=s.Point+Vector3.up*.9f;
            Vector3 toward=Flat(s.Point-transform.position);
            if(toward.sqrMagnitude<.01f) toward=transform.forward;
            toward.Normalize();
            Vector3 across=Vector3.Cross(Vector3.up,toward);
            switch(Spec.Archetype)
            {
                case EnemyArchetype.Legacy:
                {
                    // Ground stomp: a shockwave rolls outward; jump it.
                    Hazard(new EnemyHazard{Kind=HazardKind.Wave,Origin=world.SurfacePoint(transform.position),At=Now,Duration=.8f,Radius=7,Speed=1.1f,Damage=damage*.8f});
                    break;
                }
                case EnemyArchetype.FlyingStar:
                {
                    // Star shards: a wide fan of five slow bolts.
                    Vector3 origin=Muzzle(aim),forward=aim-origin;
                    for(int i=-2;i<=2;i++) Bolt(origin,Quaternion.AngleAxis(i*17,Vector3.up)*forward,Now,10,.32f,Spec.Reach+2,damage*.55f);
                    break;
                }
                case EnemyArchetype.EnergyCube:
                {
                    // Discharge: eight bolts in every direction, one of them at the player.
                    Vector3 origin=transform.position+Vector3.up*.85f;
                    for(int i=0;i<8;i++) Bolt(origin,Quaternion.AngleAxis(i*45,Vector3.up)*toward,Now,9,.3f,12,damage*.6f);
                    break;
                }
                case EnemyArchetype.StarSlime:
                {
                    // Slime spit: three blobs lobbed at the player and to both sides.
                    Vector3 origin=CombatCenter;
                    for(int i=-1;i<=1;i++)
                    {
                        Vector3 landing=i==0 ? HazardFooting(s.Point) : world.SurfacePoint(world.ReachablePoint(s.Point,s.Point+across*i*2.4f,.3f));
                        Hazard(new EnemyHazard{Kind=HazardKind.Lob,Origin=origin,Target=landing,At=Now+Mathf.Abs(i)*.14,Duration=.95f,Speed=3.4f,Radius=1.6f,Damage=damage*.7f});
                    }
                    break;
                }
                case EnemyArchetype.InfectedWyrm:
                {
                    // Toxic breath: a short, wide cone in front of the head.
                    Vector3 origin=CombatCenter+toward*Spec.BodySize*.5f;
                    Hazard(new EnemyHazard{Kind=HazardKind.Cone,Origin=origin,Direction=toward,At=Now,Duration=.6f,Radius=7,Speed=70,Damage=damage*.9f});
                    break;
                }
                case EnemyArchetype.InfectedBeetle:
                {
                    // Acid rain: drops fall on the player's path and around it.
                    Blast(s.Point,Now,.85f,1.3f,damage*.6f);
                    for(int i=0;i<4;i++)
                    {
                        float angle=i*90+Random.Range(-25f,25f);
                        Vector3 offset=Quaternion.AngleAxis(angle,Vector3.up)*toward*Random.Range(1.8f,3.2f);
                        Blast(world.ReachablePoint(s.Point,s.Point+offset,.3f),Now,.95f+i*.12f,1.3f,damage*.6f);
                    }
                    break;
                }
                case EnemyArchetype.DrillWorm:
                {
                    // Fissure: the ground erupts in a line from the worm through the player.
                    Vector3 start=world.SurfacePoint(transform.position);
                    float length=Mathf.Min(FlatDistance(start,s.Point)+3,13);
                    int count=Mathf.Max(3,Mathf.RoundToInt(length/1.8f));
                    for(int i=1;i<=count;i++)
                    {
                        Vector3 wanted=start+toward*(length*i/count);
                        Vector3 point=world.ReachablePoint(start,wanted,.3f);
                        if(FlatDistance(point,wanted)>.8f) break;
                        Blast(point,Now,.4f+i*.1f,1.4f,damage*.8f);
                    }
                    break;
                }
                case EnemyArchetype.CleanerCrab:
                {
                    // Shell spin: tucked in, it slides off toward the hero and ricochets (AstralEnemy.Shell).
                    BeginShell(s,toward);
                    return;
                }
                case EnemyArchetype.MushroomEye:
                {
                    // Mycelial eruption: three bursts chase the player along its path.
                    for(int i=0;i<3;i++)
                    {
                        Vector3 point=windupTarget ? PredictedFooting(windupTarget.transform.position,Forecast(windupTarget,.65f+i*.55f)) : s.Point;
                        Blast(point,Now,.65f+i*.55f,1.5f,damage*.75f);
                    }
                    break;
                }
                case EnemyArchetype.CoilRobot:
                {
                    // Lightning field: fifteen marks on the hero's path and around it; 0.7 s later lightning strikes each.
                    StrikeLightningField(s);
                    break;
                }
            }
            Recover();
        }
    }
}
