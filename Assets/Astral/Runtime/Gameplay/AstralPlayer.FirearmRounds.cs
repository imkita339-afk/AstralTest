using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Carbine rounds and bow arrows in flight. The server owns every round: it moves it, finds walls and bodies on the
    // swept segment and applies damage. Clients get one launch message per round and one message per event
    // (body, pierce, end) and fly a matching visual meanwhile (FirearmRoundVfx).
    // Singularity (Rift) and Картечь (Beam) are hitscan and never come through here; the beams share the volley hit rules.
    public sealed partial class AstralPlayer
    {
        public enum GunRoundEvent : byte { Body, Pierce, Wall, Expired }

        sealed class GunVolley
        {
            public int Pellets,PelletCap,Hits;
            public Vector3 Origin;
            public PlanetAttack PlanetAttack;
            public DamageMove Move=DamageMove.Hit;
            // Damage share of every further hit of the same shot on the same enemy, and Flow returned by its first hit.
            public float RepeatFactor=1,FlowGain=3;
            // The mark this shot leaves on the enemy it strikes.
            public WeaponMarkKind Leaves;
            public bool DashReturned;
            public readonly Dictionary<AstralEnemy,int> Struck=new Dictionary<AstralEnemy,int>();
        }
        sealed class GunRound
        {
            public int Id,PierceLeft;
            public FirearmRound Family;
            public FirearmSpec Spec;
            public RoundBallistics Ballistics;
            public GunVolley Volley;
            public Vector3 Position,Velocity;
            public float Traveled,Damage,Range;
            public AstralEnemy ChaseTarget;
            public readonly List<AstralEnemy> Passed=new List<AstralEnemy>(2);
            // III Шквал outer rounds: the arc they fly before going straight.
            public TempestArc Arc;
            public float ArcTime;
        }

        readonly List<GunRound> gunRounds=new List<GunRound>();
        readonly RaycastHit[] gunRayHits=new RaycastHit[12];
        int gunRoundSerial;
        const int GunWorldMask=~(1<<2);

        // focus/bow: when bow is set, the round flies a TempestArc to focus before going straight.
        void LaunchGunRound(GunVolley volley,FirearmRound family,Vector3 origin,Vector3 direction,float damage,uint seed,Vector3 focus=default,Vector3 bow=default,float power=1,float range=0,AstralEnemy target=null)
        {
            var ballistics=FirearmRules.Ballistics(family);
            var round=new GunRound
            {
                Id=++gunRoundSerial,Family=family,Spec=Gun,Ballistics=ballistics,Volley=volley,Position=origin,
                Velocity=direction*ballistics.Speed*power,Damage=damage,PierceLeft=ballistics.Pierce,
                Range=range>0 ? range : Gun.MaxRange*power,ChaseTarget=target
            };
            if(bow.sqrMagnitude>.0001f)
            {
                round.Arc=new TempestArc(origin,focus,bow,ballistics.Speed);
                round.Velocity=round.Arc.Heading(0)*ballistics.Speed;
            }
            gunRounds.Add(round);
            GunRoundLaunchClientRpc(round.Id,origin,round.Velocity,(byte)family,round.Range,seed,focus,bow);
        }

        // Called from Update on the server, also when the gun is put away: rounds already in the air finish their flight.
        void TickGunRounds(float dt)
        {
            if(gunRounds.Count==0) return;
            dt=Mathf.Min(dt,.05f);
            for(int i=gunRounds.Count-1;i>=0;i--)
            {
                var round=gunRounds[i];
                if(!AdvanceGunRound(round,dt)) gunRounds.RemoveAt(i);
            }
        }
        bool AdvanceGunRound(GunRound round,float dt)
        {
            var b=round.Ballistics;
            Vector3 from=round.Position,step;
            if(round.Arc.Valid && round.ArcTime<round.Arc.Duration)
            {
                round.ArcTime=Mathf.Min(round.Arc.Duration,round.ArcTime+dt);
                float t=round.ArcTime/round.Arc.Duration;
                step=round.Arc.At(t)-from;
                round.Velocity=round.Arc.Heading(t)*b.Speed;
            }
            else
            {
                if(round.Family==FirearmRound.Arrow) BendArrow(ref round.Velocity,from,dt);
                step=b.Step(ref round.Velocity,dt);
            }
            float length=step.magnitude,remaining=round.Range-round.Traveled;
            bool expires=length>=remaining;
            if(expires) { step*=remaining/Mathf.Max(.0001f,length);length=remaining; }
            Vector3 direction=length>.0001f ? step/length : round.Velocity.normalized;
            Vector3 to=from+step;

            // The nearest of: a wall, or a body on the swept segment (rounds have a small radius).
            float wallDistance=float.PositiveInfinity;Vector3 wallNormal=Vector3.up;
            int count=Physics.RaycastNonAlloc(from,direction,gunRayHits,length,GunWorldMask,QueryTriggerInteraction.Ignore);
            for(int h=0;h<count;h++)
            {
                var hit=gunRayHits[h];
                if(hit.distance>=wallDistance) continue;
                // Characters are bodies, not walls: enemies are found below, players never stop a round.
                if(hit.collider.GetComponentInParent<AstralPlayer>() || hit.collider.GetComponentInParent<AstralEnemy>()) continue;
                wallDistance=hit.distance;wallNormal=hit.normal;
            }
            Vector3 bodyEnd=float.IsPositiveInfinity(wallDistance) ? to : from+direction*wallDistance;
            // Resolve every pierced body before the first wall, including neighbours crossed in one frame.
            float traveledBeforeStep=round.Traveled;
            while(true)
            {
                AstralEnemy target=null;float targetAlong=float.PositiveInfinity;
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || round.Passed.Contains(enemy)) continue;
                    if(!enemy.TryBodySegment(from,bodyEnd,b.Radius,out var contact)) continue;
                    float along=Mathf.Clamp(Vector3.Dot(contact-from,direction),0,length);
                    if(along<targetAlong) { targetAlong=along;target=enemy; }
                }
                if(!target) break;
                Vector3 point=from+direction*targetAlong;
                round.Traveled=traveledBeforeStep+targetAlong;
                bool pierce=round.PierceLeft>0;
                StrikeWithGunRound(round,target,point,pierce);
                if(!pierce) return false;
                round.PierceLeft--;round.Passed.Add(target);round.Damage*=b.PierceFactor;
            }
            if(!float.IsPositiveInfinity(wallDistance))
            {
                Vector3 point=from+direction*wallDistance;
                GunRoundEventClientRpc(round.Id,point,wallNormal,GunRoundEvent.Wall,default,false,false);
                return false;
            }
            round.Position=to;round.Traveled=traveledBeforeStep+length;
            if(expires)
            {
                GunRoundEventClientRpc(round.Id,to,round.Velocity.normalized,GunRoundEvent.Expired,default,false,false);
                return false;
            }
            return true;
        }

        // Arrows curve toward the enemy that carries this player's beacon. Server and clients fly the same turn.
        internal bool BendArrow(ref Vector3 velocity,Vector3 at,float dt)
        {
            if(!TryMarkedEnemy(WeaponMarkKind.Beacon,out var prey)) return false;
            Vector3 heading=velocity.normalized,offset=prey.ClosestDamageCenter(at)-at;
            float distance=offset.magnitude;
            if(distance<.2f || distance>BowRules.BeaconRange || Vector3.Angle(heading,offset)>BowRules.BeaconCone) return false;
            velocity=Vector3.RotateTowards(heading,offset/distance,BowRules.BeaconTurn*Mathf.Deg2Rad*dt,0)*velocity.magnitude;
            return true;
        }

        void StrikeWithGunRound(GunRound round,AstralEnemy enemy,Vector3 point,bool pierce)
        {
            bool counted=false,first=false;
            if(round.Family==FirearmRound.ChaseMarker) AddChaseMark(round.Volley,enemy);
            else counted=StrikeGunVolley(round.Volley,round.Spec,enemy,point,round.Damage,round.Traveled,out first);
            if(counted && round.Family==FirearmRound.ChaseArrow && round.ChaseTarget==enemy && !round.Volley.DashReturned && HasBow && BowNode.Value==BowStage.Chase)
            {
                round.Volley.DashReturned=true;serverNextDash=0;
                DashReturnedClientRpc(point);
            }
            GunRoundEventClientRpc(round.Id,point,round.Velocity.normalized,pierce ? GunRoundEvent.Pierce : GunRoundEvent.Body,
                counted ? new WeaponContact(enemy,point) : default,counted,first);
        }
        // Shared by rounds in flight and the instant beams of Картечь. Returns whether the hit dealt damage.
        bool StrikeGunVolley(GunVolley volley,FirearmSpec spec,AstralEnemy enemy,Vector3 point,float damage,float traveled,out bool first)
        {
            volley.Struck.TryGetValue(enemy,out int count);
            first=false;
            // A target takes damage from at most PelletCap pellets of one shot.
            if(count>=volley.PelletCap) return false;
            volley.Struck[enemy]=count+1;
            if(volley.Leaves==WeaponMarkKind.Beacon) { SetMark(enemy,WeaponMarkKind.Beacon,BowRules.BeaconTime);return false; }
            // Read before the hit: a lethal one still sets off the mark it struck.
            bool marked=TryMarkedEnemy(WeaponMarkKind.Comet,out var smouldering) && smouldering==enemy;
            float dealt=enemy.TakeWeaponDamage(damage*spec.Falloff(traveled)*(count>0 ? volley.RepeatFactor : 1),this,volley.Move,volley.Origin,volley.PlanetAttack,point);
            if(dealt<=0) return false;
            if(marked) BlowCometMark(enemy,point,volley.PlanetAttack);
            if(volley.Leaves==WeaponMarkKind.Comet && enemy.IsSpawned && enemy.Health.Value>0) SetMark(enemy,WeaponMarkKind.Comet,FirearmRules.MarkTime);
            if(count==0)
            {
                if(volley.Hits++==0) { first=true;Flow.Value=Mathf.Min(MaxFlow,Flow.Value+volley.FlowGain); }
            }
            if(volley.Pellets>1 && count+1==FirearmRules.StaggerPellets) StaggerByPellets(enemy);
            return true;
        }
        void StaggerByPellets(AstralEnemy enemy)
        {
            if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || enemy.Boss.Value || enemy.Spec.Role==EnemyRole.Warden) return;
            ulong id=enemy.NetworkObjectId;
            if(gunStaggered.TryGetValue(id,out float until) && Time.time<until) return;
            gunStaggered[id]=Time.time+FirearmRules.StaggerCooldown;
            enemy.HammerReaction(FirearmRules.StaggerDuration);
        }

        // ---------------- clients ----------------
        [ClientRpc] void GunRoundLaunchClientRpc(int id,Vector3 origin,Vector3 velocity,byte family,float range,uint seed,Vector3 focus,Vector3 bow)
        {
            Vector3 muzzle=(FirearmRound)family==FirearmRound.ChaseArrow || !heroVisual ? origin : heroVisual.FirearmMuzzle(origin);
            Color tint=RoundTint((FirearmRound)family);
            var arc=bow.sqrMagnitude>.0001f ? new TempestArc(origin,focus,bow,FirearmRules.Ballistics((FirearmRound)family).Speed) : default;
            FirearmRoundVfx.Launch(this,id,(FirearmRound)family,origin,muzzle,velocity,range,seed,tint,arc);
        }
        [ClientRpc] void GunRoundEventClientRpc(int id,Vector3 point,Vector3 vector,GunRoundEvent kind,WeaponContact struck,bool counted,bool first)
        {
            FirearmRoundVfx.Event(this,id,kind,point,vector,counted);
            if(!counted) return;
            if(first) GameplayAudio.Play(GameSound.Hit,NetworkObjectId,point,IsOwner);
            ShowWeaponContact(struck,point-vector,vector,first,false);
        }
    }
}
