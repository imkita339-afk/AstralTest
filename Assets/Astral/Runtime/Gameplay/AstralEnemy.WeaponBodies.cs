using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        int WeaponBodyCount => IsKarax ? KaraxBodyCount : IsAnomaly ? AnomalyBodyCount : HasDistributedBody ? SlimeClotCount :
            Charging && biomeVisual ? Mathf.Max(1,biomeVisual.WormRegionCount) : 1;

        // The visible body part facing a point (a slime clot, a worm segment or the whole body), for blood.
        internal bool NearestBody(Vector3 toward,out Vector3 center,out float radius)
        {
            center=CombatCenter;radius=0;
            bool any=false;float best=float.PositiveInfinity;
            for(int i=0;i<WeaponBodyCount;i++)
            {
                if(!TryWeaponBody(i,out var c,out float r)) continue;
                float distance=Vector3.Distance(c,toward)-r;
                if(distance>=best) continue;
                best=distance;center=c;radius=r;any=true;
            }
            return any;
        }

        bool TryWeaponBody(int index,out Vector3 center,out float radius)
        {
            if(IsCibarius) return CibariusWeaponBody(out center,out radius);
            if(IsKarax || Spec.Archetype==EnemyArchetype.KaraxCrystal) return KaraxWeaponBody(index,out center,out radius);
            if(IsAnomaly) return AnomalyWeaponBody(index,out center,out radius);
            if(HasDistributedBody)
            {
                center=DamageCenter(index);
                radius=SlimeClotRadius;
                return true;
            }
            var spec=Spec;
            float size=spec.BodySize*(Boss.Value ? 1.5f : 1);
            if(Charging && biomeVisual && biomeVisual.WormRegionCount>0)
            {
                biomeVisual.WormRegion(index,out center,out radius);
                if(InDrillCombo && SectorWorld.Instance)
                {
                    float buried=SectorWorld.Instance.HeightAt(center)+.04f-center.y;
                    if(buried>=radius) return false;
                    if(buried>0)
                    {
                        center.y+=buried;
                        radius=Mathf.Sqrt(radius*radius-buried*buried);
                    }
                }
                return true;
            }
            center=transform.position+Vector3.up*(size*(Charging ? .35f : .5f)+spec.HoverHeight);
            bool flying=spec.Archetype==EnemyArchetype.FlyingStar || spec.Archetype==EnemyArchetype.InfectedBeetle;
            radius=size*(flying ? .43f : .34f);
            return !DrillHidden;
        }

        public bool TryBodySphere(Vector3 point,float radius,out Vector3 contact) =>
            TryBodyArea(point,point,radius,0,out contact,out _);

        internal bool TryBodyArea(Vector3 point,Vector3 sightOrigin,float radius,float height,out Vector3 contact,out float skin)
        {
            contact=default;skin=0;
            float best=float.PositiveInfinity;
            int count=WeaponBodyCount;
            for(int i=0;i<count;i++)
            {
                if(!TryWeaponBody(i,out var center,out float bodyRadius)) continue;
                Vector3 offset=center-point;
                float distance=offset.sqrMagnitude;
                if(height>0)
                {
                    if(Mathf.Abs(offset.y)>height+bodyRadius) continue;
                    offset.y=0;
                }
                float reach=radius+bodyRadius;
                if(distance>=best || offset.sqrMagnitude>reach*reach || !WeaponBodyVisible(sightOrigin,center)) continue;
                best=distance;contact=center;skin=bodyRadius;
            }
            return best<float.PositiveInfinity;
        }

        internal bool TryBodySector(Vector3 origin,Vector3 forward,float reach,float angle,out Vector3 contact,out float skin,float height=0)
        {
            contact=default;skin=0;
            float best=float.PositiveInfinity;
            Vector3 up=height>0 ? Quaternion.LookRotation(forward)*Vector3.up : Vector3.up;
            int count=WeaponBodyCount;
            for(int i=0;i<count;i++)
            {
                if(!TryWeaponBody(i,out var center,out float bodyRadius)) continue;
                Vector3 offset=center-origin;
                float distance=offset.sqrMagnitude;
                if(distance>=best) continue;
                if(height>0)
                {
                    float elevation=Vector3.Dot(up,offset);
                    if(Mathf.Abs(elevation)>height+bodyRadius) continue;
                    offset-=up*elevation;
                }
                float length=offset.magnitude;
                if(length>reach+bodyRadius) continue;
                float padding=Mathf.Asin(Mathf.Min(1,bodyRadius/Mathf.Max(.001f,length)))*Mathf.Rad2Deg;
                if(Vector3.Angle(forward,offset)>angle+padding || !WeaponBodyVisible(origin,center)) continue;
                best=distance;contact=center;skin=bodyRadius;
            }
            return best<float.PositiveInfinity;
        }

        public bool TryBodySegment(Vector3 from,Vector3 to,float radius,out Vector3 contact,int? room=null,Vector3? sightOrigin=null)
        {
            contact=default;
            Vector3 segment=to-from;
            float length=segment.magnitude;
            float best=float.PositiveInfinity;
            int count=WeaponBodyCount;
            for(int i=0;i<count;i++)
            {
                if(!TryWeaponBody(i,out var center,out float bodyRadius)) continue;
                float projection=Vector3.Dot(center-from,segment)/Mathf.Max(.0001f,segment.sqrMagnitude);
                float t=Mathf.Clamp01(projection);
                Vector3 onPath=from+segment*t;
                float reach=radius+bodyRadius;
                if(t>=best || (center-onPath).sqrMagnitude>reach*reach) continue;
                // A blink has to overlap the body's room and cannot extend past a clipped endpoint.
                if(room.HasValue && (Mathf.Abs(projection-t)*length>bodyRadius || SectorWorld.Instance.RoomAt(center)!=room.Value)) continue;
                if(!WeaponBodyVisible(onPath,center) || sightOrigin.HasValue &&
                    (!WeaponBodyVisible(sightOrigin.Value,center) || !WeaponBodyVisible(from,center))) continue;
                best=t;contact=center;
            }
            return best<float.PositiveInfinity;
        }

        static bool WeaponBodyVisible(Vector3 from,Vector3 to) => !Physics.Linecast(from,to,WorldMask,QueryTriggerInteraction.Ignore);
    }
}
