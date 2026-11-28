#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Explicit mechanical checks for the integrator's already-running host review. Does not
    // start Unity, launch a player, regenerate a floor or run automatically in a normal game.
    public static class CemeteryPolishExercise
    {
        static void Check(bool pass,string label) {if(!pass) throw new Exception("CEMETERY POLISH FAIL: "+label);Debug.Log("CEMETERY POLISH PASS: "+label);}
        static double Now => AstralPlayer.Local.NetworkManager.ServerTime.Time;
        static void Position(GameObject go,Vector3 position)
        {var cc=go.GetComponent<CharacterController>();if(cc) cc.enabled=false;go.transform.position=position;if(cc) cc.enabled=true;Physics.SyncTransforms();}
        static AstralEnemy Spawn(string id,Vector3 at,List<AstralEnemy> owned)
        {
            var session=AstralSession.Instance;int index=Array.FindIndex(session.Catalog.Enemies,s=>s.Id==id);
            Check(index>=0,"catalog entry "+id);
            var root=Object.Instantiate(session.EnemyPrefab,at,Quaternion.identity);var enemy=root.GetComponent<AstralEnemy>();
            enemy.enabled=false;enemy.RoleIndex=index;enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();owned.Add(enemy);return enemy;
        }
        static void Present(AstralEnemy enemy)
        {
            enemy.SendMessage("DrawAttack");var visual=enemy.GetComponent<CemeteryEnemyVisual>();
            visual.Present(enemy.Attack.Value,Now,enemy.EffectiveWindup,enemy.Spec.TravelTime,enemy.CemeteryLaser.Value,enemy.SlimeSwarm.Value);
        }
        static IEnumerator Charge(AstralEnemy enemy,AstralPlayer target)
        {
            enemy.CancelAttack();enemy.SendMessage("ObserveTarget",target);enemy.SendMessage("Prepare",target);
            Check(enemy.Attack.Value.Phase==EnemyAttackPhase.Windup,"actual locked windup starts");
            double end=enemy.Attack.Value.At;Vector3 locked=enemy.Attack.Value.Point;
            while(Now<end) {Present(enemy);yield return null;}
            Check(enemy.Attack.Value.Point==locked,"warning stays locked for the full windup");
            enemy.SendMessage("Execute");Present(enemy);
        }
        static IEnumerator Laser(AstralEnemy enemy)
        {
            double deadline=Now+2;
            while(enemy.CemeteryLaser.Value.Active)
            {
                if(Now>=deadline) throw new Exception("CEMETERY POLISH FAIL: laser bounded lifetime");
                enemy.SendMessage("TickCemeteryLaser");Present(enemy);yield return null;
            }
        }
        static IEnumerator Wait(float seconds,Action tick=null)
        {double until=Now+seconds;while(Now<until) {tick?.Invoke();yield return null;}}
        static IEnumerator MovingBurst(AstralEnemy star,AstralPlayer player,Vector3 laneTarget)
        {
            Vector3 forward=laneTarget-star.transform.position;forward.y=0;forward.Normalize();
            Vector3 sideways=Vector3.Cross(Vector3.up,forward);
            float offset=-.6f,speed=1.8f;
            double movedAt=Now;
            void Advance()
            {
                double now=Now;
                offset+=speed*(float)(now-movedAt);movedAt=now;
                Position(player.gameObject,SectorWorld.Instance.SurfacePoint(laneTarget+sideways*offset));
            }
            float Lead(EnemyAttackState warning)
            {
                Vector3 toTarget=player.transform.position-warning.Origin;
                float along=Vector3.Dot(toTarget,forward)/Vector3.Dot(warning.Direction,forward);
                return Vector3.Dot(warning.Direction*along-toTarget,sideways);
            }
            star.CancelAttack();
            yield return Wait(.32f,()=>{Advance();star.SendMessage("ObserveTarget",player);});
            star.SendMessage("Prepare",player);
            var first=star.Attack.Value;
            Check(first.Phase==EnemyAttackPhase.Windup && Lead(first)>.65f,"initial warning leads a strafing player");
            double deadline=Now+2.5;
            while(star.Attack.Value.Phase!=EnemyAttackPhase.Windup || star.Attack.Value.CemeteryShot!=3)
            {
                if(Now>=deadline) throw new Exception("CEMETERY POLISH FAIL: moving burst never reaches its third warning");
                Advance();star.SendMessage("TickCemeteryLaser");Present(star);
                if(star.Attack.Value.Phase==EnemyAttackPhase.Executing && star.Attack.Value.CemeteryShot==1) speed=-1.8f;
                yield return null;
            }
            Check(Lead(star.Attack.Value)<-.4f,"third warning aims ahead after the player reverses direction");
            star.CancelAttack();
        }
        static bool Lane(out Vector3 origin,out Vector3 target)
        {
            var world=SectorWorld.Instance;
            for(int i=0;i<32;i++)
            {
                float a=i*Mathf.PI*2/32;Vector3 direction=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Vector3 from=world.FindOpenPoint(0,-direction*4,1.4f),to=world.FindOpenPoint(0,from+direction*9,.6f);
                origin=from+Vector3.up*1.35f;target=to;
                if(Vector3.Distance(from,to)<8 || Vector3.Distance(from,to)>10) continue;
                Vector3 start=origin+Vector3.up*1.45f,end=to+Vector3.up*.9f,delta=end-start;
                if(!Physics.SphereCast(start,.68f,delta.normalized,out _,delta.magnitude,~(1<<2),QueryTriggerInteraction.Ignore)) return true;
            }
            origin=target=Vector3.zero;return false;
        }
        public static IEnumerator Exercise()
        {
            var player=AstralPlayer.Local;var run=RunDirector.Instance;
            Check(player && player.IsServer && run && SectorWorld.Instance,"exercise requires an existing authoritative host/world");
            Check(!Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Any(e=>e.IsSpawned),"isolated host lane has no unrelated active enemies");
            Check(Lane(out var start,out var target),"real world contains a clear nine metre lane");
            Check(RunDirector.Players.All(p=>p==player || Vector3.Distance(p.transform.position,(start+target)*.5f)>25),"other clients stand outside the isolated mechanical lane");
            var owned=new List<AstralEnemy>();GameObject wall=null;
            Vector3 playerAt=player.transform.position;float health=player.Health.Value;bool playerEnabled=player.enabled,oldInvulnerable=player.AdminInvulnerable.Value,oldTraining=run.AdminTraining.Value,runEnabled=run.enabled;
            RunPhase phase=run.Phase.Value;int hits=0;float damage=0;
            Camera camera=Camera.main;var orbit=camera ? camera.GetComponent<OrbitCamera>() : null;
            bool orbitEnabled=orbit && orbit.enabled;Vector3 cameraAt=camera ? camera.transform.position : Vector3.zero;Quaternion cameraRotation=camera ? camera.transform.rotation : Quaternion.identity;
            NetworkVariable<float>.OnValueChangedDelegate probe=(before,after)=>{if(after<before) {hits++;damage+=before-after;}};
            try
            {
                run.enabled=false;run.Phase.Value=RunPhase.Combat;run.AdminTraining.Value=true;
                if(orbit) orbit.enabled=false;
                if(camera) {Vector3 focus=(start+target)*.5f+Vector3.up;camera.transform.position=focus+new Vector3(7,8,-11);camera.transform.LookAt(focus);}
                player.enabled=false;player.AdminInvulnerable.Value=false;player.Health.Value=1000;
                Position(player.gameObject,target);yield return Wait(.3f);
                var star=Spawn("flying-star",start,owned);player.Health.OnValueChanged+=probe;
                float originalHealth=player.Health.Value;
                yield return Charge(star,player);
                Check(star.CemeteryLaser.Value.Active && hits==0 && player.Health.Value==originalHealth,"fire starts a travelling projectile with NO hitscan damage");
                double fired=star.CemeteryLaser.Value.FiredAt;
                yield return Wait(.15f,()=>{star.SendMessage("TickCemeteryLaser");Present(star);});
                Check(hits==0 && star.CemeteryLaser.Value.Active,"target takes no damage before arrival");
                yield return Laser(star);
                Check(hits==1 && Mathf.Abs(damage-star.Spec.Damage)<.01f && star.CemeteryLaser.Value.HitPlayer && star.CemeteryLaser.Value.Victim==player.NetworkObjectId,"one authoritative swept arrival hit for unchanged damage");
                Check(Now-fired>.25,"long shot has real travel time");
                star.SendMessage("TickCemeteryLaser");Check(hits==1,"ticking a completed shot cannot hit twice");
                uint firstSequence=star.CemeteryLaser.Value.Sequence;
                double burstDeadline=Now+2;
                while(star.Attack.Value.Phase!=EnemyAttackPhase.Recovery)
                {
                    if(Now>=burstDeadline) throw new Exception("CEMETERY POLISH FAIL: three-shot burst does not reach recovery");
                    star.SendMessage("TickCemeteryLaser");Present(star);yield return null;
                }
                var second=star.CemeteryShotAt(2);var third=star.CemeteryShotAt(3);
                Check(hits==3 && Mathf.Abs(damage-3*star.AttackDamage)<.01f && second.Sequence==firstSequence+1 && third.Sequence==firstSequence+2 &&
                    second.HitPlayer && third.HitPlayer,"three distinct travelling shots can each hit once");
                double firstGap=second.FiredAt-fired,secondGap=third.FiredAt-second.FiredAt;
                Check(firstGap>=AstralEnemy.CemeteryFollowupWindup && secondGap>=AstralEnemy.CemeteryFollowupWindup,
                    $"follow-up warnings finish before each shot ({firstGap:F2}s and {secondGap:F2}s between shots)");

                // A real owner teleport off the locked line supplies a deterministic dodge.
                player.Health.Value=player.MaxHealth;hits=0;damage=0;Position(player.gameObject,target);
                yield return Charge(star,player);Vector3 locked=star.Attack.Value.Point;
                Vector3 side=Vector3.Cross(Vector3.up,star.Attack.Value.Direction).normalized;
                Position(player.gameObject,target+side*4);yield return Laser(star);
                var dodgedShot=star.CemeteryLaser.Value;
                Check(hits==0 && !dodgedShot.HitPlayer && Vector3.Angle(dodgedShot.End-dodgedShot.Origin,locked-dodgedShot.Origin)<1,
                    "dodge avoids the first projectile along its locked warning");

                // Insert a physical obstacle AFTER firing: runtime sweep, not pre-clipping alone.
                Position(player.gameObject,target);yield return Charge(star,player);
                var shot=star.CemeteryLaser.Value;Vector3 direction=(shot.End-shot.Origin).normalized;
                yield return Wait(.04f,()=>{star.SendMessage("TickCemeteryLaser");Present(star);});
                wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Explicit review moving laser blocker";
                wall.transform.SetPositionAndRotation(shot.Origin+direction*3.8f,Quaternion.LookRotation(direction));wall.transform.localScale=new Vector3(4,4,.3f);Physics.SyncTransforms();
                yield return Laser(star);
                Check(hits==0 && star.CemeteryLaser.Value.Hit && !star.CemeteryLaser.Value.HitPlayer && Vector3.Distance(shot.Origin,star.CemeteryLaser.Value.Position)<4,"dynamic world blocker stops the swept head before the player");
                wall.SetActive(false);Object.Destroy(wall);wall=null;yield return null;Physics.SyncTransforms();

                Position(player.gameObject,target);
                yield return Wait(.2f,()=>star.SendMessage("ObserveTarget",player));
                yield return Charge(star,player);star.CancelAttack();
                yield return Wait(.9f,()=>Present(star));
                Check(hits==0 && !star.CemeteryLaser.Value.Active && !star.CemeteryShotAt(2).Active && !star.CemeteryShotAt(3).Active && !star.Telegraph.Value,
                    "cancel removes live projectiles and pending burst damage");
                player.Health.OnValueChanged-=probe;player.AdminInvulnerable.Value=true;
                yield return MovingBurst(star,player,target);

                // Actual server AI/controller motion, with a low solid island for spatial steering.
                wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Explicit review flight obstacle";
                wall.transform.position=SectorWorld.Instance.SurfacePoint((start+target)*.5f,1.8f);wall.transform.localScale=new Vector3(2.4f,3.6f,2.4f);Physics.SyncTransforms();
                star.Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Recovery,At=Now+8};star.enabled=true;
                float low=float.MaxValue,high=float.MinValue;Vector3 initial=star.transform.position;
                var rayMesh=star.GetComponentsInChildren<ParticleSystemRenderer>().First(renderer=>renderer.name=="Five stellar petal particles").mesh;
                var initialTip=rayMesh.vertices[rayMesh.vertexCount-1];
                bool rayBent=false;double nextPoseSample=Now+.15;
                yield return Wait(5,()=>
                {
                    float clearance=star.transform.position.y-SectorWorld.Instance.HeightAt(star.transform.position);low=Mathf.Min(low,clearance);high=Mathf.Max(high,clearance);
                    var cc=star.GetComponent<CharacterController>();Vector3 center=star.transform.position+cc.center;float half=Mathf.Max(0,cc.height*.5f-cc.radius);
                    if(Physics.CheckCapsule(center-Vector3.up*half,center+Vector3.up*half,cc.radius-.08f,~(1<<2),QueryTriggerInteraction.Ignore))
                        throw new Exception("CEMETERY POLISH FAIL: flight capsule touches real solids");
                    if(!rayBent && Now>=nextPoseSample)
                    { rayBent=Vector3.Distance(rayMesh.vertices[rayMesh.vertexCount-1],initialTip)>.025f;nextPoseSample=Now+.15; }
                });
                star.enabled=false;
                Check(high-low>.18f && Vector3.Distance(star.transform.position,initial)>1,"server root actually flies in three dimensions");
                Check(low>=StarClearanceTolerance && high<=AstralEnemy.StarMaximumClearance+.25f,"flight altitude bounded against actual terrain");
                Check(rayBent,"rendered petal bends along its length during flight");
                Object.Destroy(wall);wall=null;star.NetworkObject.Despawn();

                // A real cube jump retains server travel/area hit. Visual closure is not armor.
                var cube=Spawn("energy-cube",SectorWorld.Instance.SurfacePoint(start),owned);Position(player.gameObject,SectorWorld.Instance.SurfacePoint(start+Vector3.forward*5));
                yield return Charge(cube,player);float peak=0;double until=Now+2;
                while(cube.Attack.Value.Phase==EnemyAttackPhase.Executing)
                {Check(Now<until,"cube jump bounded lifetime");cube.SendMessage("TickExecution");Present(cube);peak=Mathf.Max(peak,cube.transform.position.y-SectorWorld.Instance.HeightAt(cube.transform.position));yield return null;}
                Check(peak>1.8f && cube.Attack.Value.Phase==EnemyAttackPhase.Recovery,"cube retains the actual arcing server jump and landing");
                yield return Wait(1,()=>Present(cube));
                var cubeVisual=cube.GetComponent<CemeteryEnemyVisual>().Cube;
                Check(cubeVisual.SegmentCount==8 && cubeVisual.Closure>.97f,"eight rigid corner plates seat around the core");cube.NetworkObject.Despawn();

                // Eight actual spawned slimes, real AI roots and common bounded mesh scheduler.
                var slimes=new List<AstralEnemy>();Position(player.gameObject,target);
                if(camera) {Vector3 focus=SectorWorld.Instance.SurfacePoint((start+target)*.5f)+Vector3.up*.6f;camera.transform.position=focus+new Vector3(7,8,-11);camera.transform.LookAt(focus);}
                for(int i=0;i<8;i++)
                {Vector3 p=SectorWorld.Instance.FindOpenPoint(0,start+new Vector3((i%4-1.5f)*2,0,(i/4)*2),1);var slime=Spawn("star-slime",p,owned);slime.enabled=true;slimes.Add(slime);}
                yield return Wait(4,()=>Check(CohesiveSlimeVisual.BuildsThisFrame<=2,"all slimes share the two-rebuild frame cap"));
                foreach(var slime in slimes)
                {
                    var liquid=slime.GetComponent<CemeteryEnemyVisual>().Slime;
                    Check(liquid && liquid.MeshBuilds>1 && liquid.SurfaceVertices>100 && liquid.SurfaceTriangles>200 && liquid.Quality>=1,"eight living slimes have dynamic surfaces and budgeted LOD");
                }
                // Actual nonlethal health damage, one shared enemy/health entry. Existing host
                // probe gains this short lifecycle check; the integrator records normal weapon
                // contact and host/client hurt-region agreement with the same replicated state.
                var split=slimes[0];foreach(var other in slimes.Skip(1)) other.NetworkObject.Despawn();
                float healthBefore=split.Health.Value;ulong idBefore=split.NetworkObjectId;
                split.TakeDamage(5);
                Check(split.HasDistributedBody && split.Health.Value==healthBefore-5 && !split.GetComponent<CharacterController>().enabled,"nonlethal damage splits one health owner and disables central hurtbox");
                uint attacks=0;double mergeDeadline=Now+18;
                while(split.HasDistributedBody)
                {
                    Check(Now<mergeDeadline,"split/gather/fusion finishes through the real world route");
                    var swarm=split.SlimeSwarm.Value;
                    for(int i=0;i<3;i++) if(swarm.Clot(i).Phase==SlimeClotPhase.Attacking) attacks|=1u<<i;
                    yield return null;
                }
                Check(attacks==7,"all three clots execute their own authoritative attack phase");
                Check(split.NetworkObjectId==idBefore && split.Health.Value==healthBefore-5 && split.GetComponent<CharacterController>().enabled,"fusion preserves one enemy ID and remaining shared health");
                Debug.Log("CEMETERY POLISH MECHANICS COMPLETE; inspect recordings for motion/material quality. Host/client observer CSV and GPU/depth comparison remain separate.");
            }
            finally
            {
                player.Health.OnValueChanged-=probe;
                if(wall) Object.Destroy(wall);
                foreach(var enemy in owned) if(enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();
                player.AdminInvulnerable.Value=oldInvulnerable;player.Health.Value=health;player.enabled=playerEnabled;Position(player.gameObject,playerAt);
                run.AdminTraining.Value=oldTraining;run.Phase.Value=phase;run.enabled=runEnabled;
                if(camera) camera.transform.SetPositionAndRotation(cameraAt,cameraRotation);if(orbit) orbit.enabled=orbitEnabled;
            }
        }
        const float StarClearanceTolerance=.4f;
    }
}
#endif
