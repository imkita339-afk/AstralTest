using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    public static class MovementVerification
    {
        static readonly List<string> results=new List<string>();
        static readonly List<UnityEngine.Object> garbage=new List<UnityEngine.Object>();
        static MovementProfile movement;
        static FootIKProfile feetProfile;
        static void Check(bool condition,string message)
        {
            if(!condition) throw new Exception("Movement verification: "+message);
            results.Add("PASS "+message);Debug.Log("PASS "+message);
        }
        static GameObject Box(string name,Vector3 position,Vector3 scale,Vector3 rotation=default)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.position=position;go.transform.localScale=scale;go.transform.rotation=Quaternion.Euler(rotation);garbage.Add(go);Physics.SyncTransforms();return go;
        }
        static CharacterMotor Actor(Vector3 position)
        {
            var go=new GameObject("Motor verification actor"){layer=2};go.transform.position=position;garbage.Add(go);
            var cc=go.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.38f;cc.center=Vector3.up*.9f;
            var motor=go.AddComponent<CharacterMotor>();motor.Initialize(movement);Physics.SyncTransforms();return motor;
        }
        static void Step(CharacterMotor motor,MotorInput input,float dt=1f/120) => motor.Tick(input,7,1.4f,2.6f,23,1.1f,dt);
        static void Settle(CharacterMotor motor) { for(int i=0;i<120;i++) Step(motor,default); }
        static float DistanceAt(int fps)
        {
            var motor=Actor(new Vector3(0,.05f,0));Settle(motor);
            for(int i=0;i<fps;i++) Step(motor,new MotorInput{Move=Vector3.forward},1f/fps);
            float distance=motor.transform.position.z;UnityEngine.Object.DestroyImmediate(motor.gameObject);return distance;
        }
        static float JumpHeight(bool held)
        {
            var motor=Actor(new Vector3(2,.05f,0));Settle(motor);float start=motor.transform.position.y,highest=start;
            for(int i=0;i<240;i++)
            {
                Step(motor,new MotorInput{JumpPressed=i==0,JumpHeld=held || i<2});highest=Mathf.Max(highest,motor.transform.position.y);
            }
            UnityEngine.Object.DestroyImmediate(motor.gameObject);return highest-start;
        }
        [MenuItem("Astral/Verify movement, trail and foot IK")]
        public static void Run()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previousScene=EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            results.Clear();garbage.Clear();
            movement=ScriptableObject.CreateInstance<MovementProfile>();garbage.Add(movement);
            feetProfile=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath).FootIK;
            try
            {
                var floor=Box("Verification floor",new Vector3(0,-.5f,0),new Vector3(80,1,80));
                float d30=DistanceAt(30),d60=DistanceAt(60),d120=DistanceAt(120);
                Check(Mathf.Abs(d30-d120)<.08f && Mathf.Abs(d60-d120)<.08f,"Movement distance stays consistent at 30 / 60 / 120 FPS");
                Check(d60>6.2f && d60<7.1f,"Ground acceleration reaches the configured running speed");
                var actor=Actor(new Vector3(-2,.05f,0));Settle(actor);Check(actor.Grounded && Mathf.Abs(actor.transform.position.y)<.08f,"Grounded capsule settles on the floor without hovering or penetration");
                for(int i=0;i<120;i++) Step(actor,new MotorInput{Move=Vector3.forward});
                float before=actor.transform.position.z;for(int i=0;i<30;i++) Step(actor,default);
                Check(actor.Velocity.magnitude<.15f && actor.transform.position.z-before<.4f,"Releasing movement brakes within a short controlled distance");
                for(int i=0;i<60;i++) Step(actor,new MotorInput{Move=Vector3.forward});
                for(int i=0;i<20;i++) Step(actor,new MotorInput{Move=Vector3.back});
                Check(actor.Velocity.z<-5,"Direction reversal responds promptly");
                UnityEngine.Object.DestroyImmediate(actor.gameObject);
                float full=JumpHeight(true),tap=JumpHeight(false);
                Check(full>2.3f && full<2.95f,"Held jump reaches the intended apex");
                Check(tap<full*.65f && tap>.2f,"Releasing jump produces a lower controllable hop");
                actor=Actor(new Vector3(-4,.05f,0));Settle(actor);int jumps=0;actor.Jumped+=_=>jumps++;
                for(int i=0;i<160;i++) Step(actor,new MotorInput{JumpPressed=i==0 || i==36 || i==50,JumpHeld=true});
                Check(jumps==2,"Double jump is available but a third airborne jump is rejected");UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor=Actor(new Vector3(-6,.05f,0));Settle(actor);int bufferedJumps=0;bool sent=false;actor.Jumped+=_=>bufferedJumps++;
                for(int i=0;i<400;i++)
                {
                    bool request=i==0 || i==20;
                    if(!sent && actor.JumpsUsed==2 && actor.Velocity.y<-2 && actor.transform.position.y<.4f) { request=true;sent=true; }
                    Step(actor,new MotorInput{JumpPressed=request,JumpHeld=true});
                }
                Check(sent && bufferedJumps==3,"A queued jump with exhausted air jumps fires on landing");UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor=Actor(new Vector3(-8,.05f,0));Settle(actor);int dashes=0;actor.Dashed+=()=>dashes++;
                Step(actor,new MotorInput{Move=Vector3.forward,DashPressed=true});
                for(int i=0;i<23;i++) Step(actor,new MotorInput{Move=Vector3.forward,DashPressed=true});
                Check(dashes==1 && !actor.Dashing && actor.DashRemaining>.7f,"Dash ends on time and cannot be spammed through its cooldown");UnityEngine.Object.DestroyImmediate(actor.gameObject);
                var ceiling=Box("Low ceiling",new Vector3(0,2.15f,0),new Vector3(3,.5f,3));actor=Actor(new Vector3(0,.05f,0));Settle(actor);float highest=0;
                for(int i=0;i<90;i++) { Step(actor,new MotorInput{JumpPressed=i==0,JumpHeld=true});highest=Mathf.Max(highest,actor.transform.position.y); }
                Check(highest<.22f && actor.Grounded,"Ceiling collisions cancel upward motion without sticking");UnityEngine.Object.DestroyImmediate(actor.gameObject);UnityEngine.Object.DestroyImmediate(ceiling);
                var wall=Box("Dash wall",new Vector3(0,1,2),new Vector3(3,2,.3f));actor=Actor(new Vector3(0,.05f,0));Settle(actor);
                for(int i=0;i<60;i++) Step(actor,new MotorInput{Move=Vector3.forward,DashPressed=i==0});
                Check(actor.transform.position.z<1.65f && !actor.Dashing,"Dash collides with walls instead of tunnelling through them");UnityEngine.Object.DestroyImmediate(actor.gameObject);UnityEngine.Object.DestroyImmediate(wall);
                UnityEngine.Object.DestroyImmediate(floor);
                TestCoyote();TestSlopeAndFeet();TestLostFoothold();TestGaitSpeeds();TestMovementEffects();TestTwoBone();TestTrail();
                Directory.CreateDirectory("Logs");File.WriteAllLines("Logs/MovementVerification.txt",results);Debug.Log("Astral movement verification: "+results.Count+" checks passed.");
            }
            finally
            {
                foreach(var item in garbage) if(item) UnityEngine.Object.DestroyImmediate(item);garbage.Clear();
                if(!Application.isBatchMode && !string.IsNullOrEmpty(previousScene)) EditorSceneManager.OpenScene(previousScene);
            }
        }
        static void TestCoyote()
        {
            var platform=Box("Coyote ledge",new Vector3(0,-.5f,0),new Vector3(3,1,3));var actor=Actor(new Vector3(0,.05f,0));Settle(actor);
            bool left=false;for(int i=0;i<120;i++) { Step(actor,new MotorInput{Move=Vector3.forward});if(!actor.Grounded) { left=true;break; } }
            for(int i=0;i<6;i++) Step(actor,new MotorInput{Move=Vector3.forward});
            Step(actor,new MotorInput{Move=Vector3.forward,JumpPressed=true,JumpHeld=true});
            Check(left && actor.JumpsUsed==1 && actor.Velocity.y>5,"Coyote time preserves a ground jump shortly after leaving a ledge");
            UnityEngine.Object.DestroyImmediate(actor.gameObject);UnityEngine.Object.DestroyImmediate(platform);
        }
        static void TestSlopeAndFeet()
        {
            var slope=Box("IK slope",Vector3.zero,new Vector3(12,.5f,12),new Vector3(0,0,20));var actor=Actor(new Vector3(-2,2,0));Settle(actor);float y=actor.transform.position.y;
            for(int i=0;i<120;i++) actor.Tick(new MotorInput{Move=Vector3.right},2,1.4f,2.6f,23,1.1f,1f/120);
            Check(actor.Grounded && actor.transform.position.y>y+.4f && Vector3.Angle(actor.GroundNormal,Vector3.up)>15,"Ground movement follows a walkable incline");UnityEngine.Object.DestroyImmediate(actor.gameObject);
            var root=new GameObject("IK verification rig");garbage.Add(root);root.transform.position=new Vector3(0,.27f,0);
            var a=new GameObject("Left foot").transform;a.SetParent(root.transform,false);var b=new GameObject("Right foot").transform;b.SetParent(root.transform,false);
            var ik=root.AddComponent<ProceduralFootIK>();ik.AutomaticUpdate=false;
            ik.Initialize(root.transform,feetProfile,new[]{new FootRig{Foot=a,Home=new Vector3(-.25f,.18f,0),StepGroup=0},new FootRig{Foot=b,Home=new Vector3(.25f,.18f,0),StepGroup=1}});
            ik.Tick(1f/60,Vector3.zero,true);
            Check(b.position.y-a.position.y>.12f,"Each foot finds its own height on a slope");
            Check(Vector3.Dot(a.up,slope.transform.up)>.98f && Vector3.Dot(b.up,slope.transform.up)>.98f,"Foot IK aligns soles with the ground normal");
            Vector3 planted=a.position;root.transform.position+=Vector3.right*.035f;ik.Tick(1f/60,Vector3.right*2,true);
            Check(Vector3.Distance(a.position,planted)<.015f,"A planted foot stays fixed while the body makes a small movement");
            float oldHeight=a.position.y;slope.transform.position+=Vector3.up*.1f;Physics.SyncTransforms();ik.Tick(1f/60,Vector3.zero,true);
            Check(Mathf.Abs(a.position.y-oldHeight-.1f)<.02f,"Planted feet follow their supporting moving surface");
            UnityEngine.Object.DestroyImmediate(slope);var flat=Box("Gait floor",new Vector3(0,-.5f,0),new Vector3(40,1,40));root.transform.position=Vector3.zero;ik.ResetFeet();bool alternates=true;
            for(int i=0;i<180;i++) { root.transform.position+=Vector3.forward*(3f/60);ik.Tick(1f/60,Vector3.forward*3,true);if(ik.MovingFeet>1) alternates=false; }
            Check(alternates && ik.CompletedSteps>5,"Two-foot gait alternates planted and stepping feet");UnityEngine.Object.DestroyImmediate(flat);UnityEngine.Object.DestroyImmediate(root);
        }
        static void TestLostFoothold()
        {
            var ledge=Box("Standing ledge",new Vector3(0,-.5f,-1),new Vector3(4,1,2));
            var bridge=Box("Retracting bridge",new Vector3(0,.05f,1),new Vector3(4,.2f,2));
            var root=new GameObject("Edge contact rig");garbage.Add(root);
            var foot=new GameObject("Foot").transform;foot.SetParent(root.transform,false);
            root.transform.position=Vector3.back*.7f;
            var ik=root.AddComponent<ProceduralFootIK>();ik.AutomaticUpdate=false;
            ik.Initialize(root.transform,feetProfile,new[]{new FootRig{Foot=foot,Home=Vector3.up*.18f}});
            ik.Tick(1f/60,Vector3.zero,true);
            root.transform.position=Vector3.back*.14f;
            ik.Tick(1f/60,Vector3.forward*5,true);
            Check(ik.MovingFeet==1,"Foot starts its swing toward the bridge");
            bridge.GetComponent<Collider>().enabled=false;Physics.SyncTransforms();
            bool touchedLedge=false;
            ik.FootPlanted+=(point,normal)=>
            {
                touchedLedge=ik.PlantedHit.collider==ledge.GetComponent<Collider>() &&
                    Vector3.Distance(foot.position,point+normal*feetProfile.FootClearance)<.001f;
            };
            for(int i=0;i<24 && ik.CompletedSteps==0;i++) ik.Tick(1f/60,Vector3.forward*5,true);
            Check(touchedLedge,"A bridge withdrawn mid-stride yields a contact on the reachable ledge under the sole");
            UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(ledge);UnityEngine.Object.DestroyImmediate(bridge);
        }
        static void TestGaitSpeeds()
        {
            var floor=Box("Gait regression floor",new Vector3(0,-.5f,0),new Vector3(200,1,200));
            foreach(int fps in new[]{30,60,120}) foreach(float speed in new[]{1.5f,7,9.8f})
            {
                var root=new GameObject("Gait regression rig");garbage.Add(root);
                var a=new GameObject("Left").transform;var b=new GameObject("Right").transform;a.SetParent(root.transform,false);b.SetParent(root.transform,false);
                var ik=root.AddComponent<ProceduralFootIK>();ik.AutomaticUpdate=false;
                ik.Initialize(root.transform,feetProfile,new[]{new FootRig{Foot=a,Home=new Vector3(-.25f,.18f,.1f),StepGroup=0},new FootRig{Foot=b,Home=new Vector3(.25f,.18f,.1f),StepGroup=1}});
                ik.Tick(1f/fps,Vector3.zero,true);float bias=0,maxBehind=0,maxAhead=0;bool alternating=true;
                for(int i=0;i<fps*3;i++)
                {
                    root.transform.position+=Vector3.forward*(speed/fps);ik.Tick(1f/fps,Vector3.forward*speed,true);
                    alternating&=ik.MovingFeet<=1;
                    foreach(var foot in new[]{a,b})
                    {
                        float offset=foot.position.z-root.transform.position.z-.1f;
                        maxBehind=Mathf.Max(maxBehind,-offset);maxAhead=Mathf.Max(maxAhead,offset);
                        if(i>=fps) bias+=offset/(fps*4);
                    }
                }
                Debug.Log($"GAIT {speed}m/s {fps}fps: behind={maxBehind:F3}, ahead={maxAhead:F3}, mean={bias:F3}, steps={ik.CompletedSteps}");
                Check(alternating && ik.CompletedSteps>=8 && maxBehind<.73f && maxAhead>.18f && Mathf.Abs(bias)<.22f,$"Feet keep up with {speed} m/s at {fps} FPS, with alternating steps and a centered stride");
                root.transform.rotation=Quaternion.Euler(0,180,0);
                for(int i=0;i<fps;i++) { root.transform.position+=Vector3.back*(speed/fps);ik.Tick(1f/fps,Vector3.back*speed,true); }
                Check(Vector3.Distance(a.position,root.transform.TransformPoint(ik.Feet[0].Home))<.86f && Vector3.Distance(b.position,root.transform.TransformPoint(ik.Feet[1].Home))<.86f,$"A sharp reversal keeps the feet in reach at {speed} m/s and {fps} FPS");
                int steps=ik.CompletedSteps;
                for(int i=0;i<fps/2;i++) { root.transform.position+=Vector3.forward*(23f/fps);ik.Tick(1f/fps,Vector3.forward*23,false); }
                Check(ik.CompletedSteps==steps && Vector3.Distance(a.position,root.transform.TransformPoint(ik.Feet[0].Home))<.19f && Vector3.Distance(b.position,root.transform.TransformPoint(ik.Feet[1].Home))<.19f,$"Airborne dash carries both feet with the body at {fps} FPS without false footsteps");
                for(int i=0;i<fps;i++) ik.Tick(1f/fps,Vector3.zero,true);
                steps=ik.CompletedSteps;for(int i=0;i<fps;i++) ik.Tick(1f/fps,Vector3.zero,true);
                Check(ik.CompletedSteps==steps,$"Idle feet settle without repeated footsteps at {fps} FPS after {speed} m/s movement");
                UnityEngine.Object.DestroyImmediate(root);
            }
            UnityEngine.Object.DestroyImmediate(floor);
        }
        static void TestMovementEffects()
        {
            var go=new GameObject("Movement effects regression");garbage.Add(go);
            var effects=go.AddComponent<LocomotionEffects>();effects.Initialize();var ps=go.GetComponentInChildren<ParticleSystem>();
            ps.Simulate(8,true,true);effects.Step(Vector3.zero,Vector3.up,Vector3.forward*7);
            Check(ps.particleCount>=9 && ps.main.loop,"Foot contact emits visible dust even after the emitter's initial duration");
            ps.Clear();effects.Dash(Vector3.up,Vector3.forward);int burst=ps.particleCount;
            effects.Motion(Vector3.up,Vector3.forward,true,true);
            for(int i=1;i<=6;i++) effects.Motion(Vector3.up+Vector3.forward*i*.5f,Vector3.forward,true,true);
            var particles=new ParticleSystem.Particle[ps.particleCount];ps.GetParticles(particles);float last=0;
            foreach(var particle in particles) last=Mathf.Max(last,particle.position.z);
            Debug.Log($"DASH burst={burst}, total={ps.particleCount}, last={last}, space={ps.main.simulationSpace}");
            Check(burst>=20 && ps.particleCount>burst+30 && last>2.7f && ps.main.simulationSpace==ParticleSystemSimulationSpace.World,"Dash emits a takeoff burst and a world-space trail along the travelled path");
            int count=ps.particleCount;effects.Motion(Vector3.forward*4,Vector3.forward,false,true);
            Check(ps.particleCount==count,"Dash trail emission stops when the dash ends");
            UnityEngine.Object.DestroyImmediate(go);
        }
        static void TestTwoBone()
        {
            var upper=new GameObject("Upper leg").transform;garbage.Add(upper.gameObject);upper.position=new Vector3(0,2,0);
            var lower=new GameObject("Lower leg").transform;lower.SetParent(upper,false);lower.localPosition=new Vector3(0,-.6f,.1f);
            var end=new GameObject("Foot").transform;end.SetParent(lower,false);end.localPosition=new Vector3(0,-.6f,-.1f);
            float first=Vector3.Distance(upper.position,lower.position),second=Vector3.Distance(lower.position,end.position);Vector3 target=new Vector3(.35f,.95f,.12f);
            ProceduralFootIK.SolveTwoBone(upper,lower,end,target,new Vector3(0,1,2));
            Check(Vector3.Distance(end.position,target)<.003f,"Two-bone IK reaches a valid foot target");
            Check(Mathf.Abs(Vector3.Distance(upper.position,lower.position)-first)<.0001f && Mathf.Abs(Vector3.Distance(lower.position,end.position)-second)<.0001f,"IK preserves upper and lower bone lengths");
            ProceduralFootIK.SolveTwoBone(upper,lower,end,new Vector3(10,2,0),new Vector3(10,2,0));
            Check(float.IsFinite(end.position.x) && Vector3.Distance(upper.position,end.position)<=first+second+.001f,"Unreachable and collinear IK targets remain finite and bounded");UnityEngine.Object.DestroyImmediate(upper.gameObject);
        }
        static void TestTrail()
        {
            var trail=new WorldSpaceMotionTrail();trail.Reset(Vector3.zero,Vector3.back,.1f);Vector3 oldTail=trail[trail.Count-1];
            trail.Tick(Vector3.right*.1f,Vector3.right,Vector3.right*6,.1f,.14f,1f/60);
            Check(Vector3.Distance(oldTail,trail[trail.Count-1])<.2f,"Turning the character does not rigidly rotate the existing trail");
            trail.Tick(Vector3.right*20,Vector3.right,Vector3.zero,.1f,.14f,1f/60);
            Check(Vector3.Distance(trail[0],trail[trail.Count-1])<2,"Teleporting resets the trail instead of drawing a room-length streak");
            for(int i=0;i<600;i++) trail.Tick(Vector3.right*20,Vector3.forward,Vector3.zero,.1f,.14f,1f/120);
            Check(Vector3.Distance(trail[trail.Count-1],Vector3.right*20+Vector3.back*1.2f)<.08f,"A stopped trail settles smoothly behind the character");
        }
    }
}
