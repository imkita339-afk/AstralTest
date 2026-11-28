#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    sealed partial class VisualReworkCapture
    {
        Color32[] SlimeGpuImage(Camera camera,RenderTexture target,Texture2D image,string name)
        {
            camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,256,256),0,0);image.Apply();
            File.WriteAllBytes(FileAt(name+".png"),image.EncodeToPNG());return image.GetPixels32();
        }
        IEnumerator DistributedWeaponHits()
        {
            // A narrow damage-query fixture, separate from recordings of natural AI.
            // Trigger the real split, then freeze three surface-conforming hurt regions
            // at known separated points so the old empty-centroid defect is observable.
            ClearEnemies();var world=SectorWorld.Instance;Vector3 anchor=world.SurfacePoint(world.Position(0),.02f);
            int role=System.Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==EnemyArchetype.StarSlime);
            var enemy=Instantiate(session.EnemyPrefab,anchor,Quaternion.identity).GetComponent<AstralEnemy>();
            enemy.enabled=false;enemy.RoleIndex=role;enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();enemy.Health.Value=1000;
            enemy.TakeDamage(1,player);
            Check(enemy.HasDistributedBody,"nonlethal real damage activates the distributed hurt-region fixture");
            var swarm=enemy.SlimeSwarm.Value;
            for(int i=0;i<3;i++)
            {
                float angle=(i*120-90)*Mathf.Deg2Rad;var clot=swarm.Clot(i);
                clot.Position=world.SurfacePoint(anchor+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*5,.02f);
                clot.Origin=clot.Point=clot.Position;clot.Phase=SlimeClotPhase.Resting;swarm.Set(i,clot);
            }
            enemy.SlimeSwarm.Value=swarm;Physics.SyncTransforms();yield return null;
            Check(!enemy.GetComponent<CharacterController>().enabled,"distributed fixture has no empty central controller");
            driveHammer=true;
            try
            {
                Check(player.TryAdminEquipHammer(HammerBranch.Universal,out _),"body fixture uses the normal authoritative hammer");
                Position(player.gameObject,anchor);player.Motor.ResetMotion();player.Recover(1);float health=enemy.Health.Value;
                Check(player.TryBeginHammer(false,Vector3.forward),"body fixture accepts ordinary swing through the empty center");
                yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,5);
                Check(enemy.Health.Value==health,"ordinary swing through the empty split center causes no damage");
                for(int i=0;i<3;i++)
                {
                    Position(player.gameObject,world.SurfacePoint(swarm.Clot(i).Position-Vector3.forward*1.4f,.05f));player.Motor.ResetMotion();
                    player.Recover(1);health=enemy.Health.Value;float expected=player.HammerOrdinaryDamage;
                    Check(player.TryBeginHammer(false,Vector3.forward),"ordinary swing targets actual clot "+i);
                    yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,5);
                    Check(Mathf.Abs(health-enemy.Health.Value-expected)<.02f,"actual clot takes exactly one parent weapon hit "+i);
                }
                player.Form.Value=WeaponForm.Emitter;player.Evolution.Value=1;
                foreach(bool clotHit in new[]{false,true})
                {
                    Position(player.gameObject,world.SurfacePoint(clotHit ? swarm.Clot(0).Position-Vector3.forward*1.8f : anchor,.05f));player.Motor.ResetMotion();
                    health=enemy.Health.Value;Vector3 aim=clotHit ? (enemy.DamageCenter(0)-player.transform.position-Vector3.up).normalized : Vector3.forward;
                    Call(player,"AttackServerRpc",aim,false);yield return Wait(.12f);
                    Check(clotHit ? enemy.Health.Value<health : enemy.Health.Value==health,"ordinary emitter hits the actual body and rejects the empty split center / "+clotHit);
                    yield return Wait(player.Weapon.Interval+.15f);
                }
                Position(player.gameObject,anchor);player.Motor.ResetMotion();player.Recover(1);
                Check(player.TryAdminEquipHammer(HammerBranch.ChargedThrow,out _),"body fixture uses the normal boomerang");
                health=enemy.Health.Value;int hits=player.HammerFlightHits;holdHammer=true;
                Check(player.TryBeginHammer(true,Vector3.forward),"body fixture accepts real boomerang charge");
                yield return Until(()=>player.HammerReady,3);holdHammer=false;
                Check(player.TryReleaseHammer(true,Vector3.forward),"body fixture releases real boomerang through the gap");
                yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,6);
                Check(enemy.Health.Value==health && player.HammerFlightHits==hits,"outbound and return segments do not hit the empty split center");
            }
            finally {driveHammer=holdHammer=false;player.CancelHammerCombat();if(enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();}
        }
        IEnumerator SlimeGpuChecks()
        {
            // Actual component/material/mesh in an isolated GPU fixture, separate from AI recordings.
            var fixture=new GameObject("Explicit live-liquid GPU depth fixture");fixture.transform.position=StudioPoint+Vector3.left*1000;
            var target=new RenderTexture(256,256,24,RenderTextureFormat.ARGB32);target.Create();
            var pixels=new Texture2D(256,256,TextureFormat.RGBA32,false);var previous=RenderTexture.active;
            var material=new Material(Shader.Find("Unlit/Color")){color=new Color(.06f,.72f,.06f)};
            try
            {
                var cameraObject=new GameObject("Isolated liquid GPU camera");cameraObject.transform.SetParent(fixture.transform,false);
                cameraObject.transform.localPosition=new Vector3(0,.4f,-3);
                var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=.92f;
                camera.nearClipPlane=.1f;camera.farClipPlane=10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
                camera.cullingMask=1<<31;camera.targetTexture=target;camera.depthTextureMode=DepthTextureMode.Depth;
                var liquidObject=new GameObject("Actual production liquid component");liquidObject.transform.SetParent(fixture.transform,false);
                var liquid=liquidObject.AddComponent<CohesiveSlimeVisual>();liquid.Present(1f/60,Vector3.zero,.2f,0,false);
                foreach(var part in liquidObject.GetComponentsInChildren<Transform>()) part.gameObject.layer=31;
                var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.name="Opaque depth witness";blocker.layer=31;
                blocker.transform.SetParent(fixture.transform,false);blocker.transform.localPosition=new Vector3(0,.4f,1);
                blocker.transform.localScale=new Vector3(4,4,.08f);blocker.GetComponent<Renderer>().sharedMaterial=material;
                Destroy(blocker.GetComponent<Collider>());blocker.SetActive(false);
                yield return null;yield return null;
                Check(liquid.SurfaceVertices>100 && liquid.GetComponentsInChildren<Renderer>().All(r=>r.sharedMaterial && r.sharedMaterial.shader.isSupported),"actual dynamic liquid mesh and shaders render on this GPU");
                var solo=SlimeGpuImage(camera,target,pixels,"GPU-Slime-liquid-alone");
                blocker.SetActive(true);var rear=SlimeGpuImage(camera,target,pixels,"GPU-Slime-opaque-behind");
                int translucent=0,visible=0;
                for(int i=0;i<solo.Length;i++)
                {
                    if(solo[i].r+solo[i].g+solo[i].b>25) visible++;
                    if(solo[i].r+solo[i].b>22 && rear[i].g>solo[i].g+5 && rear[i].g<175 && rear[i].r+rear[i].b>22) translucent++;
                }
                Check(visible>200 && translucent>30,"actual liquid shell transmits the rear opaque witness while retaining its purple surface");
                blocker.transform.localPosition=new Vector3(0,.4f,-1);
                var front=SlimeGpuImage(camera,target,pixels,"GPU-Slime-opaque-foreground");
                foreach(var renderer in liquid.GetComponentsInChildren<Renderer>()) renderer.enabled=false;
                var opaque=SlimeGpuImage(camera,target,pixels,"GPU-Slime-foreground-control");
                int leaked=front.Zip(opaque,(a,b)=>Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)>6 ? 1 : 0).Sum();
                Check(leaked<16,"actual liquid and submerged core do not shine through a foreground opaque surface");
                foreach(var renderer in liquid.GetComponentsInChildren<Renderer>()) renderer.enabled=true;
                blocker.SetActive(false);
                var second=new GameObject("Second actual intersecting liquid");second.transform.SetParent(fixture.transform,false);second.transform.localPosition=new Vector3(.32f,0,.24f);
                var overlap=second.AddComponent<CohesiveSlimeVisual>();overlap.Present(1f/60,new Vector3(.6f,0,0),.1f,0,false);
                foreach(var part in second.GetComponentsInChildren<Transform>()) part.gameObject.layer=31;
                yield return null;yield return null;SlimeGpuImage(camera,target,pixels,"GPU-Slime-overlapping-live-surfaces");
                File.WriteAllText(FileAt("slime-gpu.txt"),"ColorSpace="+QualitySettings.activeColorSpace+"\nvisiblePixels="+visible+"\ntranslucentWitnessPixels="+translucent+"\nforegroundLeakPixels="+leaked+"\n");
            }
            finally { RenderTexture.active=previous;target.Release();Destroy(target);Destroy(pixels);Destroy(material);Destroy(fixture); }
        }
        IEnumerator EnemyPolish()
        {
            yield return MotionScene();
            Screen.SetResolution(960,600,FullScreenMode.Windowed);yield return Wait(.35f);
            var sharedLaser=Resources.Load<Material>("CemeteryPolish/LaserEnergy");
            Check(sharedLaser,"actual authored LaserEnergy resource before world transition");
            if(mode=="enemy-polish")
            {
                yield return CemeteryPolishExercise.Exercise();
                Check(true,"owner live mechanics probe completed (dodge, delayed hit, dynamic blocker, cancel, flight, jump, eight-slime budget)");
            }
            else
            {
                // Reproduce the observed asset-lifetime defect with an actual inactive
                // pooled effect, without repeating the already passed mechanics probe.
                CemeteryImpactVfx.Emit(player.transform.position,Vector3.up,0,1);yield return Wait(.65f);
            }
            yield return MotionScene();
            Check(sharedLaser && Resources.Load<Material>("CemeteryPolish/LaserEnergy")==sharedLaser,"world transition preserves shared authored contact material after pooled effect use");
            yield return DistributedWeaponHits();
            yield return EnemyMotion();
            yield return SlimeGpuChecks();
            Screen.SetResolution(960,600,FullScreenMode.Windowed);yield return Wait(.35f);
            ClearEnemies();yield return null;
            var world=SectorWorld.Instance;Vector3 point=world.SurfacePoint(world.Position(0),.05f);
            int role=System.Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==EnemyArchetype.StarSlime);
            foreach(int count in new[]{1,3,8})
            {
                Position(player.gameObject,point);GameCamera(point,22);
                for(int i=0;i<count;i++)
                {
                    Vector3 at=world.FindOpenPoint(0,point+new Vector3((i%4-1.5f)*1.6f,0,3+(i/4)*1.7f),1);
                    var enemy=Instantiate(session.EnemyPrefab,at,Quaternion.identity).GetComponent<AstralEnemy>();enemy.RoleIndex=role;enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();enemy.Health.Value=1000;
                    Check(enemy.GetComponent<CemeteryEnemyVisual>().Slime,"actual AI slime uses the liquid component; no fallback cube");
                }
                foreach(bool reduced in new[]{false,true})
                {
                    session.SetReducedEffects(reduced);title="Polish-liquid-AI-"+count+"-"+(reduced ? "reduced" : "full");
                    var recorder=VisualFrameRecorder.Begin(FileAt(title),15,()=>"actual-AI-slimes-"+count+"-mesh-builds-this-frame-"+CohesiveSlimeVisual.BuildsThisFrame);
                    yield return Wait(3.2f);yield return EndRecord(recorder);
                    Check(CohesiveSlimeVisual.BuildsThisFrame<=2,"actual ordinary-camera liquid population retains shared rebuild cap "+count);
                }
                ClearEnemies();yield return Wait(.2f);
            }
            session.SetReducedEffects(oldReduced);
        }
    }
}
#endif
