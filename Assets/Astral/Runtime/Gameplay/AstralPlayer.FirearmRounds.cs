using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Carbine rounds in flight. The server owns every round: it moves it, finds walls and bodies on the
    // swept segment and applies damage. Clients get one launch message per round and one message per event
    // (body, pierce, ricochet, end) and fly a matching visual meanwhile (FirearmRoundVfx).
    // Singularity (Rift) stays hitscan and never comes through here.
    public sealed partial class AstralPlayer
    {
        public enum GunRoundEvent : byte { Body, Pierce, Ricochet, Wall, Expired }

        sealed class GunVolley
        {
            public int Pellets,PelletCap,Hits;
            public Vector3 Origin;
            public readonly Dictionary<AstralEnemy,int> Struck=new Dictionary<AstralEnemy,int>();
        }
        sealed class GunRound
        {
            public int Id,PierceLeft,RicochetsLeft;
            public FirearmRound Family;
            public FirearmSpec Spec;
            public RoundBallistics Ballistics;
            public GunVolley Volley;
            public Vector3 Position,Velocity;
            public float Traveled,Damage;
            public AstralEnemy LastStruck;
            public readonly List<AstralEnemy> Passed=new List<AstralEnemy>(2);
        }

        readonly List<GunRound> gunRounds=new List<GunRound>();
        readonly RaycastHit[] gunRayHits=new RaycastHit[12];
        int gunRoundSerial;
        const int GunWorldMask=~(1<<2);

        void LaunchGunRound(GunVolley volley,FirearmRound family,Vector3 origin,Vector3 direction,float damage,uint seed)
        {
            var ballistics=FirearmRules.Ballistics(family);
            var round=new GunRound
            {
                Id=++gunRoundSerial,Family=family,Spec=Gun,Ballistics=ballistics,Volley=volley,Position=origin,
                Velocity=direction*ballistics.Speed,Damage=damage,PierceLeft=ballistics.Pierce,RicochetsLeft=ballistics.Ricochets
            };
            gunRounds.Add(round);
            GunRoundLaunchClientRpc(round.Id,origin,round.Velocity,(byte)family,round.Spec.MaxRange,seed);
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
            if(b.Seek>0) SteerGunRound(round,dt);
            round.Velocity+=Vector3.down*b.Gravity*dt;
            Vector3 from=round.Position,step=round.Velocity*dt;
            float length=step.magnitude,remaining=round.Spec.MaxRange-round.Traveled;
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
            AstralEnemy target=null;float targetAlong=float.PositiveInfinity;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || round.Passed.Contains(enemy)) continue;
                if(!enemy.TryBodySegment(from,bodyEnd,b.Radius,out var contact)) continue;
                float along=Mathf.Clamp(Vector3.Dot(contact-from,direction),0,length);
                if(along<targetAlong) { targetAlong=along;target=enemy; }
            }

            if(target)
            {
                Vector3 point=from+direction*targetAlong;
                round.Traveled+=targetAlong;
                bool pierce=round.PierceLeft>0;
                StrikeWithGunRound(round,target,point,pierce);
                if(!pierce) return false;
                round.PierceLeft--;round.Passed.Add(target);round.Damage*=b.PierceFactor;
                // The pierced body does not stop the rest of this step.
                round.Position=point+direction*.05f;
                return round.Traveled<round.Spec.MaxRange;
            }
            if(!float.IsPositiveInfinity(wallDistance))
            {
                Vector3 point=from+direction*wallDistance;
                round.Traveled+=wallDistance;
                if(round.RicochetsLeft>0 && round.Traveled<round.Spec.MaxRange-.5f)
                {
                    round.RicochetsLeft--;
                    Vector3 bounce=Vector3.Reflect(round.Velocity,wallNormal)*b.RicochetSpeed;
                    // Never skim along a surface: lift the bounce a little off it.
                    if(Vector3.Dot(bounce.normalized,wallNormal)<.18f) bounce=(bounce.normalized+wallNormal*.25f).normalized*bounce.magnitude;
                    round.Velocity=bounce;round.Position=point+wallNormal*.06f;round.Passed.Clear();
                    GunRoundEventClientRpc(round.Id,round.Position,round.Velocity,GunRoundEvent.Ricochet,default,false,false);
                    return true;
                }
                GunRoundEventClientRpc(round.Id,point,wallNormal,GunRoundEvent.Wall,default,false,false);
                return false;
            }
            round.Position=to;round.Traveled+=length;
            if(expires)
            {
                GunRoundEventClientRpc(round.Id,to,round.Velocity.normalized,GunRoundEvent.Expired,default,false,false);
                return false;
            }
            return true;
        }

        void SteerGunRound(GunRound round,float dt)
        {
            var b=round.Ballistics;
            Vector3 heading=round.Velocity.normalized,at=round.Position;
            float bestScore=float.PositiveInfinity;Vector3 bestWay=heading;
            float cone=Mathf.Cos(b.SeekCone*Mathf.Deg2Rad);
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || round.Passed.Contains(enemy)) continue;
                Vector3 offset=enemy.ClosestDamageCenter(at)-at;
                float distance=offset.magnitude;
                if(distance<.3f || distance>b.SeekRange) continue;
                Vector3 way=offset/distance;
                float facing=Vector3.Dot(way,heading);
                if(facing<cone) continue;
                float score=distance*(2-facing);
                if(score>=bestScore || GunWallBetween(at,offset*.92f)) continue;
                bestScore=score;bestWay=way;
            }
            if(bestScore<float.PositiveInfinity)
                round.Velocity=Vector3.RotateTowards(heading,bestWay,b.Seek*Mathf.Deg2Rad*dt,0)*round.Velocity.magnitude;
        }

        // Only the world blocks: characters (the target's own body included) never count as walls.
        bool GunWallBetween(Vector3 from,Vector3 offset)
        {
            float length=offset.magnitude;
            if(length<.01f) return false;
            int count=Physics.RaycastNonAlloc(from,offset/length,gunRayHits,length,GunWorldMask,QueryTriggerInteraction.Ignore);
            for(int h=0;h<count;h++)
            {
                var c=gunRayHits[h].collider;
                if(!c.GetComponentInParent<AstralPlayer>() && !c.GetComponentInParent<AstralEnemy>()) return true;
            }
            return false;
        }
        void StrikeWithGunRound(GunRound round,AstralEnemy enemy,Vector3 point,bool pierce)
        {
            var volley=round.Volley;
            volley.Struck.TryGetValue(enemy,out int count);
            bool counted=false,first=false;
            // A target takes damage from at most PelletCap pellets of one shot.
            if(count<round.Spec.PelletCap)
            {
                volley.Struck[enemy]=count+1;
                float dealt=enemy.TakeWeaponDamage(round.Damage*round.Spec.Falloff(round.Traveled),this,DamageMove.Hit,volley.Origin);
                if(dealt>0)
                {
                    counted=true;
                    if(count==0)
                    {
                        RegisterPlanetWeaponHit();
                        if(volley.Hits++==0) { first=true;Flow.Value=Mathf.Min(MaxFlow,Flow.Value+3); }
                    }
                    if(volley.Pellets>1 && count+1==FirearmRules.StaggerPellets) StaggerByPellets(enemy);
                }
            }
            GunRoundEventClientRpc(round.Id,point,round.Velocity.normalized,pierce ? GunRoundEvent.Pierce : GunRoundEvent.Body,
                counted ? new WeaponContact(enemy,point) : default,counted,first);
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
        [ClientRpc] void GunRoundLaunchClientRpc(int id,Vector3 origin,Vector3 velocity,byte family,float range,uint seed)
        {
            Vector3 muzzle=heroVisual ? heroVisual.FirearmMuzzle(origin) : origin;
            Color tint=FirearmRules.RoundTint((FirearmRound)family);tint.a=PlanetVfxStyle.Opacity(this);
            FirearmRoundVfx.Launch(this,id,(FirearmRound)family,origin,muzzle,velocity,range,seed,tint);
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
