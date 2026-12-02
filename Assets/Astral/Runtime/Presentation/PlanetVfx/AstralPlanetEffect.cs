using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    enum AstralPlanetEffectKind : byte { Moon,Wave,Cloud,Missile,Fear }
    // Client presentation. Earth follows real server flight states, not a target-directed fake arc.
    sealed class AstralPlanetEffect : MonoBehaviour
    {
        static readonly Dictionary<(AstralPlayer,int),AstralPlanetEffect> earthFlights=new Dictionary<(AstralPlayer,int),AstralPlanetEffect>();
        public int Token,Item;
        AstralPlayer owner;
        AstralPlanetEffectKind kind;
        PlanetMatterView view;
        MoonSurfaceLight moon;
        AstralEnemy targetEnemy;
        Vector3 point,end,missilePosition,missileVelocity;
        EarthBallistics.State motion;
        double motionAt=double.NegativeInfinity,motionExpires;
        float gravity,born,duration,radius;
        int floorRevision,fearBody=-1;
        bool rendered,clipped,terminated;
        Color tint;
        internal bool IsEarthFlight => kind==AstralPlanetEffectKind.Missile;
        internal Vector3 RenderedPosition => missilePosition;
        internal Vector3 RenderedVelocity => missileVelocity;
        double ServerNow => owner && owner.NetworkManager ? owner.NetworkManager.ServerTime.Time : Time.timeAsDouble;
        static AstralPlanetEffect Initialize(AstralPlayer owner,int token,int item,AstralPlanetEffectKind kind,Vector3 point,float radius,float duration,ulong targetId)
        {
            var go=new GameObject("Planet polish / "+kind){layer=2};go.transform.SetParent(owner.transform,false);go.transform.SetPositionAndRotation(point,Quaternion.identity);
            var e=go.AddComponent<AstralPlanetEffect>();e.owner=owner;e.Token=token;e.Item=item;e.kind=kind;e.point=e.missilePosition=point;
            e.radius=radius;e.duration=duration;e.born=Time.time;e.floorRevision=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            var identity=kind==AstralPlanetEffectKind.Moon ? PlanetVfxIdentity.Moon : kind==AstralPlanetEffectKind.Wave ? PlanetVfxIdentity.Neptune :
                kind==AstralPlanetEffectKind.Cloud ? PlanetVfxIdentity.Pluto : kind==AstralPlanetEffectKind.Missile ? PlanetVfxIdentity.Earth : PlanetVfxIdentity.Phobos;
            e.tint=PlanetVfxStyle.Color(identity);e.tint.a=PlanetVfxStyle.Opacity(owner);
            if(kind==AstralPlanetEffectKind.Fear && owner.NetworkManager && owner.NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId,out var obj))
                e.targetEnemy=obj.GetComponent<AstralEnemy>();
            if(kind==AstralPlanetEffectKind.Moon) e.moon=MoonSurfaceLight.Create(go.transform,point,radius,duration,e.tint.a);
            else e.view=new PlanetMatterView(kind,go.transform,e.tint);
            return e;
        }
        public static void Create(AstralPlayer owner,int token,int item,AstralPlanetEffectKind kind,Vector3 point,Vector3 end,float radius,float duration,ulong targetId,int body=-1)
        {
            if(!owner) return;
            var e=Initialize(owner,token,item,kind,point,radius,duration,targetId);
            e.fearBody=body;e.end=end;
            if(kind==AstralPlanetEffectKind.Missile)
            {
                // Compatibility for the explicitly labelled old presentation shelf only.
                // Actual Earth gameplay uses ApplyEarthState from the authoritative server RPC.
                var launch=EarthBallistics.Plan(PlanetFlightMath.N(point),PlanetFlightMath.N(end));
                e.SetMotion(point,PlanetFlightMath.U(launch.State.Velocity),launch.Gravity,e.ServerNow,e.ServerNow+duration);
            }
            e.Draw();
        }
        public static void CreateMoon(AstralPlayer owner,int token,int item,Vector3 point,float radius,float duration,double activatedAt)
        {
            if(!owner) return;
            float elapsed=(float)Math.Max(0,(owner.NetworkManager ? owner.NetworkManager.ServerTime.Time : activatedAt)-activatedAt);
            if(elapsed>=duration) return;
            var e=Initialize(owner,token,item,AstralPlanetEffectKind.Moon,point,radius,duration,0);
            e.born=Time.time-elapsed;e.Draw();
        }
        public static void ApplyEarthState(AstralPlayer owner,int token,int item,Vector3 position,Vector3 velocity,float gravity,double at,double expiresAt)
        {
            if(!owner || (owner.NetworkManager && owner.NetworkManager.ServerTime.Time>=expiresAt)) return;
            var key=(owner,token);
            if(!earthFlights.TryGetValue(key,out var effect) || !effect || effect.terminated)
            {
                float remaining=(float)Math.Max(.01,expiresAt-(owner.NetworkManager ? owner.NetworkManager.ServerTime.Time : at));
                effect=Initialize(owner,token,item,AstralPlanetEffectKind.Missile,position,.18f,remaining,0);
                earthFlights[key]=effect;
            }
            effect.SetMotion(position,velocity,gravity,at,expiresAt);
        }

        internal static void ResolveEarth(AstralPlayer owner,int token,Vector3 point,bool impact,Vector3 normal)
        {
            if(earthFlights.TryGetValue((owner,token),out var effect) && effect) effect.Resolve(point,impact,normal);
        }

        void OnDestroy()
        {
            if(kind!=AstralPlanetEffectKind.Missile) return;
            var key=(owner,Token);
            if(earthFlights.TryGetValue(key,out var effect) && effect==this) earthFlights.Remove(key);
        }
        void SetMotion(Vector3 position,Vector3 velocity,float acceleration,double at,double expiresAt)
        {
            if(at<motionAt) return;
            motion=PlanetFlightMath.State(position,velocity);gravity=acceleration;motionAt=at;motionExpires=expiresAt;clipped=false;
        }
        void Update()
        {
            if(!owner || !owner.IsSpawned || owner.Health.Value<=0 || (Time.time-born>.3f && !owner.HasPlanetVisualSource(Item)) || !RunDirector.Instance || floorRevision!=RunDirector.Instance.Floor.Value.Revision ||
                (kind==AstralPlanetEffectKind.Missile ? ServerNow>=motionExpires : Time.time-born>=duration))
            { terminated=true;Destroy(gameObject); }
        }
        void LateUpdate() { if(!terminated) Draw(); }
        void Draw()
        {
            Vector3 location=point,direction=Vector3.forward;
            // Neptune's wave runs from point to end along the ground; the view needs the full path, not a unit vector.
            if(kind==AstralPlanetEffectKind.Wave) direction=end-point;
            else if(kind==AstralPlanetEffectKind.Missile)
            {
                float dt=(float)Math.Max(0,Math.Min(EarthBallistics.MaxPrediction,ServerNow-motionAt));
                var sample=EarthBallistics.Step(motion,gravity,dt);Vector3 candidate=PlanetFlightMath.U(sample.Position);
                missileVelocity=PlanetFlightMath.U(sample.Velocity);
                if(rendered && !owner.IsServer)
                {
                    Vector3 segment=candidate-missilePosition;
                    // A client may stop the visual at local geometry, but only the server
                    // resolves the missile or applies damage. No local target homing occurs.
                    if(!clipped && segment.sqrMagnitude>.000001f && Physics.SphereCast(missilePosition,EarthBallistics.WorldRadius,segment.normalized,out var hit,segment.magnitude,~(1<<2),QueryTriggerInteraction.Ignore))
                    { candidate=missilePosition+segment.normalized*hit.distance;clipped=true; }
                    else if(clipped) candidate=missilePosition;
                }
                missilePosition=candidate;location=candidate;direction=missileVelocity;rendered=true;
            }
            else if(kind==AstralPlanetEffectKind.Fear)
            {
                if(!targetEnemy || !targetEnemy.IsSpawned || targetEnemy.Health.Value<=0) { terminated=true;Destroy(gameObject);return; }
                if(targetEnemy.HasDistributedBody)
                {
                    if(fearBody<0)
                    {
                        // If the marked enemy has just split, continue from its last marked position.
                        float best=float.PositiveInfinity;
                        for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
                        {
                            float d=(targetEnemy.DamageCenter(i)-point).sqrMagnitude;
                            if(d<best) { best=d;fearBody=i; }
                        }
                    }
                    point=targetEnemy.DamageCenter(fearBody);
                    location=point+Vector3.up*(targetEnemy.SlimeClotRadius+.19f);
                }
                else
                {
                    point=targetEnemy.CombatCenter;
                    location=point+Vector3.up*(targetEnemy.Spec.BodySize*.5f+.22f);
                }
            }
            transform.SetPositionAndRotation(location,Quaternion.identity);
            if(moon) moon.SetAge(Time.time-born);
            else view.Draw(location,direction,radius,Time.time-born,duration);
        }
        internal static void DrawTerrainRing(LineRenderer line,Vector3 center,float radius,float lift) => PlanetVfxStyle.Arc(line,center,radius,0,360,lift);
        internal static LineRenderer CreateLine(string name,Transform parent,Color color,float width) => PlanetVfxStyle.Line(name,parent,color,width);
        public void Resolve(Vector3 position,bool impact,Vector3 normal=default)
        {
            if(terminated) return;terminated=true;
            if(impact) PlanetContactVfx.Play(position,normal.sqrMagnitude>.01f ? normal : Vector3.up,tint,.72f,false,owner ? owner.transform : null);
            Destroy(gameObject);
        }
    }
}
