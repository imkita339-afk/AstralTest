using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        // Ordinary enemies keep the original CombatCenter/LOS route. A split
        // slime contributes real clot regions, never its empty logical root.
        static bool TryPlanetTargetPoint(AstralEnemy enemy,Vector3 from,out Vector3 point,out int body)
        {
            body=-1;point=enemy.CombatCenter;
            if(!enemy.HasDistributedBody) return !Physics.Linecast(from,point,PlanetWorldMask,QueryTriggerInteraction.Ignore);
            point=enemy.ClosestDamageCenter(from);float best=float.PositiveInfinity;bool visible=false;
            for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
            {
                Vector3 center=enemy.DamageCenter(i);float distance=(center-from).sqrMagnitude;
                if(distance>=best || Physics.Linecast(from,center,PlanetWorldMask,QueryTriggerInteraction.Ignore)) continue;
                visible=true;best=distance;point=center;body=i;
            }
            return visible;
        }
        static Vector3 PlanetTargetPoint(AstralEnemy enemy,Vector3 from)
        {
            TryPlanetTargetPoint(enemy,from,out var point,out _);return point;
        }
        static bool TryDistributedPlanetArea(AstralEnemy enemy,Vector3 point,float radius,float lift,out Vector3 contact)
        {
            contact=enemy.ClosestDamageCenter(point);float best=float.PositiveInfinity;bool hit=false;
            float bodyRadius=enemy.SlimeClotRadius,reach=radius+bodyRadius;
            for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
            {
                Vector3 center=enemy.DamageCenter(i),delta=center-point;
                // Preserve the existing ground-area height limit. Radius belongs
                // to the effect; the clot's physical extent may overlap its edge.
                if(Mathf.Abs(center.y-bodyRadius-point.y)>3) continue;
                delta.y=0;float distance=delta.sqrMagnitude;
                if(distance>reach*reach || distance>=best || Physics.Linecast(point+Vector3.up*lift,center,PlanetWorldMask,QueryTriggerInteraction.Ignore)) continue;
                hit=true;best=distance;contact=center;
            }
            return hit;
        }
        static Vector3 PlanetAreaContact(AstralEnemy enemy,Vector3 point,float radius)
        {
            if(enemy.HasDistributedBody && TryDistributedPlanetArea(enemy,point,radius,.7f,out var contact)) return contact;
            return enemy.HasDistributedBody ? enemy.ClosestDamageCenter(point) : enemy.CombatCenter;
        }
        // Resolve the skin facing the field before damage can split or despawn the body.
        static Vector3 PlanetSurfaceContact(AstralEnemy enemy,Vector3 source,float radius,out Vector3 normal)
        {
            Vector3 center=PlanetAreaContact(enemy,source,radius);
            normal=(source-center).normalized;
            if(normal.sqrMagnitude<.01f) normal=Vector3.up;
            if(enemy.HasDistributedBody) return center+normal*enemy.SlimeClotRadius;
            var body=enemy.GetComponent<CharacterController>();
            if(body && body.enabled)
            {
                float reach=body.bounds.extents.magnitude+Vector3.Distance(center,body.bounds.center)+.15f;
                if(body.Raycast(new Ray(center+normal*reach,-normal),out var hit,2*reach))
                { normal=hit.normal;return hit.point; }
            }
            return center;
        }
        static void InitializeEarthBodies(EarthMissile missile)
        {
            missile.Distributed=missile.Target.HasDistributedBody;
            missile.BodyGeneration=missile.Target.SlimeSwarm.Value.Sequence;
            TryPlanetTargetPoint(missile.Target,missile.Position,out missile.PreviousTarget,out missile.TargetBody);
            if(missile.Distributed)
                for(int i=0;i<AstralEnemy.SlimeClotCount;i++) missile.PreviousBodies[i]=missile.CurrentBodies[i]=missile.Target.DamageCenter(i);
        }
        static Vector3 PrepareEarthBodies(EarthMissile missile,out Vector3 previous)
        {
            bool distributed=missile.Target.HasDistributedBody;
            uint generation=missile.Target.SlimeSwarm.Value.Sequence;
            Vector3 point=missile.Target.CombatCenter;int body=-1;
            previous=missile.Distributed ? point : missile.PreviousTarget;
            if(distributed)
            {
                bool continuous=missile.Distributed && missile.BodyGeneration==generation;
                TryPlanetTargetPoint(missile.Target,missile.Position,out point,out body);
                if(body<0)
                {
                    // With all bodies occluded the existing physical flight still
                    // meets world collision; it does not invent a visible root.
                    float best=float.PositiveInfinity;
                    for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
                    { float d=(missile.Target.DamageCenter(i)-missile.Position).sqrMagnitude;if(d<best) { best=d;body=i;point=missile.Target.DamageCenter(i); } }
                }
                for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
                {
                    var current=missile.Target.DamageCenter(i);missile.CurrentBodies[i]=current;
                    if(!continuous || (current-missile.PreviousBodies[i]).sqrMagnitude>EarthBallistics.TargetTeleportDistance*EarthBallistics.TargetTeleportDistance)
                        missile.PreviousBodies[i]=current;
                }
                // Aim velocity never bridges two clot identities. Collision below
                // still sweeps every same-index body along its own real history.
                previous=continuous && body==missile.TargetBody ? missile.PreviousBodies[body] : point;
            }
            missile.Distributed=distributed;missile.BodyGeneration=generation;missile.TargetBody=body;return point;
        }
        static void CommitEarthBodies(EarthMissile missile)
        {
            if(missile.Distributed)
                for(int i=0;i<AstralEnemy.SlimeClotCount;i++) missile.PreviousBodies[i]=missile.CurrentBodies[i];
        }
        static bool TryEarthDistributedContact(EarthMissile missile,Vector3 from,Vector3 to,float begin,float end,out float fraction,out Vector3 targetPoint)
        {
            fraction=float.PositiveInfinity;targetPoint=default;bool hit=false;
            for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
            {
                Vector3 a=Vector3.Lerp(missile.PreviousBodies[i],missile.CurrentBodies[i],begin);
                Vector3 b=Vector3.Lerp(missile.PreviousBodies[i],missile.CurrentBodies[i],end);
                if(!EarthBallistics.TargetContact(PlanetFlightMath.N(from),PlanetFlightMath.N(to),PlanetFlightMath.N(a),PlanetFlightMath.N(b),EarthBallistics.WorldRadius+missile.Target.SlimeClotRadius,out float t) || t>=fraction) continue;
                Vector3 center=Vector3.Lerp(a,b,t),contact=Vector3.Lerp(from,to,t);
                if(Physics.Linecast(contact,center,PlanetWorldMask,QueryTriggerInteraction.Ignore)) continue;
                fraction=t;targetPoint=center;hit=true;
            }
            return hit;
        }
    }
}
