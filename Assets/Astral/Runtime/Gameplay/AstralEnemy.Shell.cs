using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Second attacks with their own motion: the cleaner crab's shell spin and the coil robot's lightning field.
    public sealed partial class AstralEnemy
    {
        // ------------------------------------------------------------------ cleaner crab: shell spin
        // It crouches, tucks in and spins like a kicked shell: it slides off toward the hero with only a little
        // steering, and every wall it hits sends it back toward the hero. The attack state stays Executing while
        // it spins, so every client poses the spin from the replicated state (BiomeEnemyVisual).
        internal const float ShellWindup=1.05f,ShellDuration=3.6f;
        const float ShellSpeed=11.5f,ShellSteer=42,ShellHitRadius=.55f;
        const int ShellBounces=4;
        Vector3 shellHeading;
        int shellBounces;
        float shellBounceGrace;

        void BeginShell(EnemyAttackState s,Vector3 toward)
        {
            shellHeading=toward.sqrMagnitude>.01f ? toward.normalized : transform.forward;
            shellBounces=0;shellBounceGrace=0;struck.Clear();
            s.Phase=EnemyAttackPhase.Executing;s.At=Now;s.Origin=transform.position;s.Direction=shellHeading;
            Attack.Value=s;Telegraph.Value=false;
        }

        void TickShell(EnemyAttackState s)
        {
            float dt=Mathf.Min(Time.deltaTime,.05f);
            float age=(float)(Now-s.At);
            if(age>=ShellDuration || shellBounces>ShellBounces) { EndShell();return; }
            var world=SectorWorld.Instance;
            var target=windupTarget && windupTarget.IsSpawned && windupTarget.Health.Value>0 ? windupTarget : null;
            // Light control: it slides, the heading only leans toward the hero.
            if(target)
            {
                Vector3 want=Flat(target.transform.position-transform.position);
                if(want.sqrMagnitude>.04f) shellHeading=Vector3.RotateTowards(shellHeading,want.normalized,ShellSteer*Mathf.Deg2Rad*dt,0).normalized;
            }
            float slowdown=Mathf.Lerp(1,.45f,Mathf.InverseLerp(ShellDuration-.9f,ShellDuration,age));
            Vector3 step=shellHeading*(ShellSpeed*slowdown*MoveSpeedFactor*dt);
            Vector3 before=CombatCenter;
            Vector3 wanted=transform.position+step;
            Vector3 reachable=world.ReachablePoint(transform.position,wanted,controller.radius+.08f);
            bool edge=FlatDistance(reachable,wanted)>.05f;
            var flags=Move(Flat(reachable-transform.position));
            DamageSegment(before,CombatCenter,Spec.BodySize*.5f+ShellHitRadius);
            shellBounceGrace-=dt;
            if(((flags&CollisionFlags.Sides)!=0 || edge) && shellBounceGrace<=0)
            {
                // Ricochet: off the wall and back toward the hero.
                shellBounces++;shellBounceGrace=.18f;struck.Clear();
                Vector3 back=-shellHeading;
                Vector3 toHero=target ? Flat(target.transform.position-transform.position) : Vector3.zero;
                Vector3 heading=toHero.sqrMagnitude>.25f ? Vector3.Slerp(back,toHero.normalized,.8f) : Quaternion.AngleAxis(Random.Range(-50f,50f),Vector3.up)*back;
                shellHeading=Flat(heading).normalized;
                if(shellHeading.sqrMagnitude<.5f) shellHeading=back;
                CemeteryImpactClientRpc(CombatCenter-back*controller.radius,back,2,.55f);
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position,audioTarget);
                s.Direction=shellHeading;Attack.Value=s;
            }
        }

        void EndShell()
        {
            Recover();
            recoilRemaining=0;groundVelocity=Vector3.zero;
            // A dizzy beat after the spin: the opening to punish it.
            var state=Attack.Value;state.At=System.Math.Max(state.At,Now+1.1);Attack.Value=state;
        }

        // ------------------------------------------------------------------ coil robot: lightning field
        const int LightningMarks=15;
        const float LightningDelay=.7f,LightningRadius=1.05f;
        static uint lightningGroups;

        void StrikeLightningField(EnemyAttackState s)
        {
            var world=SectorWorld.Instance;
            var target=windupTarget && windupTarget.IsSpawned && windupTarget.Health.Value>0 ? windupTarget : null;
            Vector3 feet=target ? target.transform.position : s.Point;
            Vector3 heading=Flat(targetVelocity);
            float speed=heading.magnitude;
            heading=speed>.5f ? heading/speed : Flat(feet-transform.position).normalized;
            uint group=++lightningGroups;if(group==0) group=++lightningGroups;
            for(int i=0;i<LightningMarks;i++)
            {
                // Leads along the hero's path; the spread widens the further ahead a mark lies.
                float u=i/(float)(LightningMarks-1);
                float lead=Mathf.Lerp(.15f,1.15f,u);
                Vector3 center=target ? PredictedFooting(feet,Forecast(target,lead+LightningDelay*.5f)) : feet+heading*lead*3;
                Vector2 jitter=Random.insideUnitCircle*Mathf.Lerp(.6f,2.6f,Mathf.Sqrt(Random.value));
                if(i==0) jitter=Vector2.zero;
                Vector3 wanted=center+new Vector3(jitter.x,0,jitter.y);
                Vector3 point=world.ReachablePoint(center,wanted,.3f);
                Hazard(new EnemyHazard{Kind=HazardKind.Blast,Origin=HazardFooting(point),At=Now,Delay=LightningDelay+i*.012f,
                    Radius=LightningRadius,Damage=AttackDamage*.8f,Group=group});
            }
        }
    }
}
