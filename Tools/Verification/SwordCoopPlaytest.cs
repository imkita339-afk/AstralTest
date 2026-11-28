// Copied into the runtime assembly of the verification project by Run-SwordCoop.ps1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed class SwordCoopPlaytest : MonoBehaviour
    {
        readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        readonly HashSet<int> cuts=new HashSet<int>(), observedThrusts=new HashSet<int>();
        readonly Vector3[] firstTip=new Vector3[3], lastTip=new Vector3[3];
        readonly float[] sampleSpans=new float[3];
        int sampledSequence=-1;
        Vector3 sweepStart;
        string output,role;
        bool active, observedSheath, observedEcho, shadowPhotographed, slashPhotographed, blinkPhotographed;
        int visibleShadowPixels;
        double deadline, echoDelay, lastThrustEnd;
        AstralPlayer me,other;
        AstralSession session;
        AstralEnemy target;
        Vector3 arena;
        int checks;
        string Report => Path.Combine(output,role+".txt");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-check-sword");
            if(i<0 || i+2>=args.Length) return;
            var test=new GameObject("Sword co-op playtest").AddComponent<SwordCoopPlaytest>();
            test.role=args[i+1];test.output=args[i+2];test.active=true;
            test.deadline=Time.realtimeSinceStartupAsDouble+285;
            test.steps.Push(test.Run());
        }
        void Update()
        {
            if(!active) return;
            try
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new TimeoutException("playtest deadline");
                if(role=="client" && other && other.IsSpawned && other.HasSword) Observe();
                if(steps.Count==0) {Log("PASS "+checks+" checks");active=false;Application.Quit();return;}
                var top=steps.Peek();
                if(!top.MoveNext()) steps.Pop();
                else if(top.Current is IEnumerator child) steps.Push(child);
            }
            catch(Exception e) {Log("FAIL "+e);Debug.LogException(e);active=false;Application.Quit(1);}
        }
        void Log(string message) => File.AppendAllText(Report,message+"\n");
        void Check(bool value,string message) { if(!value) throw new Exception(message);checks++;Log("OK "+message); }
        void Signal(string name) => File.WriteAllText(Path.Combine(output,name+".signal"),role);
        bool Signalled(string name) => File.Exists(Path.Combine(output,name+".signal"));
        static IEnumerator Until(Func<bool> f,string label,float timeout=24)
        {
            double end=Time.realtimeSinceStartupAsDouble+timeout;
            while(!f()) {if(Time.realtimeSinceStartupAsDouble>end) throw new TimeoutException(label);yield return null;}
        }
        IEnumerator Idle() => Until(()=>me.Sword.Value.Action==SwordAction.Idle,"end of stroke");
        static IEnumerator Wait(float seconds)
        {
            double end=Time.timeAsDouble+seconds;while(Time.timeAsDouble<end) yield return null;
        }
        IEnumerator Run()
        {
            yield return Until(()=>UnityEngine.Rendering.SplashScreen.isFinished,"splash",90);
            session=AstralSession.Instance;session.Port=17943;session.RequestedSeed=71334;session.ForcedBiome=0;
            QualitySettings.vSyncCount=0;Application.targetFrameRate=45;
            var hud=session.GetComponent<AstralHUD>();hud.enabled=false;
            if(role=="client") {yield return Until(()=>Signalled("host-ready"),"host startup",120);session.Address="127.0.0.1:17943";}
            int attempts=session.Attempts;session.StartSession(role=="host");PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance.IsSpawned,"spawn");
            me=AstralPlayer.Local;hud.enabled=true;
            if(role=="host") Signal("host-ready");
            yield return Until(()=>me.CanChooseSwordAtStart && RunDirector.Players.Length==2,"eligible in starting sanctuary",65);
            other=RunDirector.Players.First(p=>p!=me);me.ChooseForm(WeaponForm.Sword);
            yield return Until(()=>me.HasSword && other.HasSword,"two independent normal weapon choices");
            yield return Wait(.2f);
            Check(me.Blade && me.Blade.SwordModel && me.Blade.KatanaModel && me.Blade.ScabbardModel && me.Blade.ShadowKatanaModel,
                "all three weapon tiers and the scabbard have imported assets");
            Check(Rig(me).Find("Sword").gameObject.activeInHierarchy && !Rig(me).Find("Katana").gameObject.activeSelf,"tier I equipped visibly");
            var grip=Rig(me).Find("Sword");var body=grip.parent.parent;
            Check(Vector3.Distance(grip.position,body.Find("Floating hand 1").position)<.015f &&
                Vector3.Distance(grip.position,body.Find("Floating hand 0").position)>.4f,"right hand holds grip and left stays free");
            var filters=grip.GetComponentsInChildren<MeshFilter>();var bounds=new Bounds(Vector3.zero,Vector3.zero);
            foreach(var filter in filters) foreach(var v in filter.sharedMesh.vertices) bounds.Encapsulate(grip.InverseTransformPoint(filter.transform.TransformPoint(v)));
            Check(Mathf.Abs(bounds.max.y-me.Blade.Range)<.05f,"imported cutting tip matches authored sweep ("+bounds+")");
            yield return VerifySwordAdmin(hud);
            if(role=="host") yield return Host();else yield return Client();
        }
        IEnumerator VerifySwordAdmin(AstralHUD hud)
        {
            if(role=="client")
            {
                hud.SetAdminOpen(true);
                Check(!AstralHUD.CapturesInput && !me.TryAdminEquipSword(3,out _) && me.Evolution.Value==1,
                    "remote owner cannot open F1 or equip a sword tier through it");
                foreach(int tier in new[]{3,2,1})
                {
                    yield return Until(()=>Signalled("admin-sword-"+tier),"host equips tier "+tier);
                    yield return Until(()=>other.HasSword && other.Evolution.Value==tier &&
                        Rig(other).Find("Katana").gameObject.activeSelf==(tier==2) &&
                        Rig(other).Find("ShadowKatana").gameObject.activeSelf==(tier==3) &&
                        Rig(other).Find("Sword").gameObject.activeSelf==(tier==1),"tier "+tier+" on observer");
                    Check(me.Evolution.Value==1,"observer sees the host's tier "+tier+" and keeps its own weapon");
                    Signal("observed-admin-sword-"+tier);
                }
                yield break;
            }

            var run=RunDirector.Instance;
            Check(!me.CanAdvanceSword && run.Sector.Value==1 && !run.FloorCleared,
                "normal upgrades are locked at the start of the run");
            hud.SetAdminOpen(true);
            Check(AstralHUD.CapturesInput,"host can open F1");
            Check(!me.TryAdminEquipSword(0,out _) && !me.TryAdminEquipSword(4,out _) && me.Evolution.Value==1,
                "invalid tiers leave equipped sword intact");
            Check(me.TryAdminEquipHammer(HammerBranch.Universal,out _) && me.Form.Value==WeaponForm.Heavy,
                "the hammer tab can still equip the hammer");
            foreach(int tier in new[]{3,2,1})
            {
                Check(me.TryAdminEquipSword(tier,out _) && me.HasSword && me.Evolution.Value==tier,
                    "host can equip sword tier "+tier+" immediately at the start");
                Signal("admin-sword-"+tier);
                yield return Until(()=>Signalled("observed-admin-sword-"+tier),"observer sees admin tier "+tier);
            }
            hud.SetAdminOpen(false);
        }
        IEnumerator CloseInventory()
        {
            session.GetComponent<AstralHUD>().SetBoardOpen(false);
            yield return Until(()=>!AstralHUD.CapturesInput,"return to combat controls");
        }
        IEnumerator CollectRewards()
        {
            var run=RunDirector.Instance;
            if(!run.RewardsPending) yield break;
            Log("Collecting floor "+run.Sector.Value+" reward. Boss cube "+run.BossDropReady.Value+", floor cleared "+run.FloorCleared);
            if(run.BossDropReady.Value)
                foreach(var player in RunDirector.Players)
                    if(!player.BossRewardClaimed.Value) player.TeleportOwnerClientRpc(run.BossDropPosition.Value);
            double end=me.CombatTime+12;
            while(run.RewardsPending)
            {
                if(me.PendingReward.Value>0 && me.RewardIndices.Length>0) me.TakeReward(me.RewardIndices[0]);
                if(me.CombatTime>end) throw new Exception("Reward pending: "+run.Phase.Value+" / "+string.Join(", ",RunDirector.Players.Select(p=>p.OwnerClientId+" claimed="+p.BossRewardClaimed.Value+" draft="+p.PendingReward.Value)));
                yield return null;
            }
        }
        static Transform Rig(AstralPlayer p) => p.GetComponentInChildren<NebulaHeroVisual>().transform.Find("Nebula silhouette/Equipped one-handed blade");
        void Observe()
        {
            var s=other.Sword.Value;var rig=Rig(other);if(!rig) return;
            var sword=rig.Find("Sword");
            float strokePhase=s.Phase(other.CombatTime);
            if(s.Action==SwordAction.Slash && strokePhase>.28f && strokePhase<.73f && sword.gameObject.activeInHierarchy)
            {
                var tip=Quaternion.Inverse(Quaternion.LookRotation(s.Aim))*(sword.position+sword.up*other.Blade.Range-other.transform.position);
                if(sampledSequence!=s.Sequence) { sampledSequence=s.Sequence;sweepStart=tip; }
                var delta=tip-sweepStart;
                float span=s.Combo==0 ? delta.x : s.Combo==1 ? -delta.x : -delta.y;
                if(span>sampleSpans[s.Combo])
                {
                    cuts.Add(s.Combo);sampleSpans[s.Combo]=span;firstTip[s.Combo]=sweepStart;lastTip[s.Combo]=tip;
                }
                if(!slashPhotographed && strokePhase>.53f)
                {
                    CaptureObserverRender("slash-observer.png");
                    slashPhotographed=true;
                }
            }
            if(s.Action==SwordAction.Thrust)
            {
                observedThrusts.Add(s.Sequence);
                if(other.HasShadow) lastThrustEnd=s.Began+s.Duration;
                if(!blinkPhotographed && s.Blink && strokePhase>SwordMotion.BlinkPhase+.1f)
                {
                    CaptureObserverRender("blink-observer.png");
                    blinkPhotographed=true;
                }
            }
            if(other.HasKatana && s.Action==SwordAction.Charge && s.Phase(other.CombatTime)>=1)
            {
                var blade=rig.Find(other.HasShadow ? "ShadowKatana" : "Katana");var sheath=rig.Find("Scabbard");
                if(blade.gameObject.activeInHierarchy && sheath.gameObject.activeInHierarchy &&
                    Vector3.Distance(blade.position+blade.up*SwordMotion.EdgeStart,sheath.position)<.05f && Vector3.Dot(blade.up,sheath.up)>.99f) observedSheath=true;
            }
            var ghost=rig.Find("Katana shadow");
            if(ghost && ghost.gameObject.activeInHierarchy && !observedEcho)
            {
                observedEcho=true;echoDelay=other.CombatTime-lastThrustEnd;
            }
            bool extending=false;
            foreach(var echo in other.SwordEchoes)
            {
                float phase=echo.Phase(other.CombatTime);
                if(echo.Combo==0 && echo.Remaining==1 && phase>.42f && phase<.9f) extending=true;
            }
            if(ghost && ghost.gameObject.activeInHierarchy && !shadowPhotographed && extending)
            {
                visibleShadowPixels=CaptureObserverRender("shadow-observer.png",ghost);
                shadowPhotographed=visibleShadowPixels>15;
            }
        }
        int CaptureObserverRender(string filename,Transform ghost=null)
        {
            // Hidden standalone windows can have an empty swap chain. Render this observer's
            // actual gameplay camera into a texture and measure the ghost's contribution.
            var camera=Camera.main;var prior=camera.targetTexture;var activeTarget=RenderTexture.active;
            const int w=800,h=500;
            var buffer=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var frame=new Texture2D(w,h,TextureFormat.RGB24,false);
            var models=ghost ? ghost.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray() : Array.Empty<MeshRenderer>();
            try
            {
                camera.targetTexture=buffer;camera.Render();RenderTexture.active=buffer;
                frame.ReadPixels(new Rect(0,0,w,h),0,0);frame.Apply();var visible=frame.GetPixels32();
                File.WriteAllBytes(Path.Combine(output,filename),frame.EncodeToPNG());
                if(models.Length==0) return 0;
                foreach(var r in models) r.enabled=false;
                camera.Render();RenderTexture.active=buffer;frame.ReadPixels(new Rect(0,0,w,h),0,0);frame.Apply();
                var hidden=frame.GetPixels32();int pixels=0;
                for(int i=0;i<visible.Length;i++)
                    if(Mathf.Abs(visible[i].r-hidden[i].r)+Mathf.Abs(visible[i].g-hidden[i].g)+Mathf.Abs(visible[i].b-hidden[i].b)>36) pixels++;
                return pixels;
            }
            finally
            {
                foreach(var r in models) r.enabled=true;
                camera.targetTexture=prior;RenderTexture.active=activeTarget;RenderTexture.ReleaseTemporary(buffer);Destroy(frame);
            }
        }
        IEnumerator HoldPrimary(int strokes)
        {
            var seen=new HashSet<int>();
            while(seen.Count<strokes)
            {
                me.HandleSwordButtons(true,false,false,false,Vector3.forward);
                var s=me.Sword.Value;
                if(s.Action==SwordAction.Slash && seen.Add(s.Sequence)) Check(s.Combo==((seen.Count-1)%3),"held primary cut "+(s.Combo+1));
                yield return null;
            }
            yield return Idle();var last=me.ActionSequence.Value;yield return Wait(.22f);
            Check(me.ActionSequence.Value==last,"release ends primary chain");
        }
        IEnumerator Charge(int count,bool shortCharge=false,Vector3? direction=null)
        {
            var aim=direction ?? Vector3.forward;
            me.HandleSwordButtons(false,true,true,false,aim);
            double start=me.CombatTime;
            while(shortCharge ? me.CombatTime-start<.16 : me.SwordCharges<count)
            {
                if(me.CombatTime-start>5) throw new Exception("charge timed out: "+me.Sword.Value.Action+" / "+me.Flow.Value+" / "+me.SwordCost);
                me.HandleSwordButtons(false,true,false,false,aim);yield return null;
            }
        }
        void Release(Vector3 direction) => me.HandleSwordButtons(false,false,false,true,direction);
        static Vector3 Ground(Vector3 p) => SectorWorld.Instance.SurfacePoint(p,.035f);
        static void PlaceTarget(AstralEnemy e,Vector3 p,Vector3? attackDirection=null)
        {
            var cc=e.GetComponent<CharacterController>();
            cc.enabled=false;
            var side=Vector3.Cross(Vector3.up,attackDirection ?? Vector3.forward);
            e.transform.SetPositionAndRotation(Ground(p),Quaternion.LookRotation(side));
            e.Health.Value=1200;
            cc.enabled=true;
            Physics.SyncTransforms();
        }
        void Arrange(float distance,Vector3? direction=null)
        {
            var aim=direction ?? Vector3.forward;
            me.TeleportOwnerClientRpc(Ground(arena));me.transform.rotation=Quaternion.LookRotation(aim);
            var enemies=Living();target=enemies[0];
            for(int i=0;i<enemies.Length;i++)
            {
                enemies[i].TrainingTarget.Value=true;
                PlaceTarget(enemies[i],arena+(i==0 ? aim*distance : Vector3.Cross(Vector3.up,aim)*(5+i)),aim);
            }
            me.Recover(1);
        }
        static AstralEnemy[] Living() => FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned && e.Health.Value>0).OrderBy(e=>e.Boss.Value).ThenBy(e=>e.NetworkObjectId).ToArray();
        IEnumerator Host()
        {
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            int room=world.Layout.End;
            arena=world.FindOpenPoint(room,world.Position(room),.8f);
            me.TeleportOwnerClientRpc(Ground(arena));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat && Living().Length>1,"ordinary encounter with live AI");
            yield return Until(()=>Signalled("observer-ready"),"observer fully spawned");
            yield return FightLiveOpponent();
            Arrange(1.55f);
            other.TeleportOwnerClientRpc(Ground(arena+Vector3.left*3));
            float hp=target.Health.Value;yield return HoldPrimary(3);
            Check(hp-target.Health.Value>=me.WeaponImpact(false).Evaluate(me.Stats)*2.9f,"three live cuts damaged target");
            Arrange(3.15f);yield return Charge(1,true);float mana=me.Flow.Value;Release(Vector3.forward);
            yield return Idle();Check(Mathf.Abs(mana-me.Flow.Value)<.2f,"early release cancels without spending mana");
            Arrange(3.15f);yield return Charge(1);hp=target.Health.Value;mana=me.Flow.Value;
            Vector3 before=me.transform.position;Release(Vector3.forward);
            Check(Mathf.Abs(me.Flow.Value-(mana-me.SwordCost))<.05f,"tier I cost debited once");
            float farthest=before.z,rise=0,retreat=0;double began=me.CombatTime;
            while(me.CombatTime<began+SwordMotion.ThrustDuration+.24)
            {
                var at=me.transform.position;farthest=Mathf.Max(farthest,at.z);
                if(target.Health.Value<hp) {rise=Mathf.Max(rise,at.y-before.y);retreat=Mathf.Max(retreat,farthest-at.z);}
                yield return null;
            }
            Check(target.Health.Value<hp && farthest>before.z+.28f && rise>.3f && retreat>.2f,
                "lunge and recoil distances: forward "+(farthest-before.z).ToString("F2")+", up "+rise.ToString("F2")+", back "+retreat.ToString("F2")+", HP lost "+(hp-target.Health.Value));
            yield return Idle();
            Arrange(3.15f);yield return Charge(1);hp=target.Health.Value;before=me.transform.position;Release(Vector3.left);
            yield return Idle();Check(target.Health.Value==hp && me.transform.position.x<before.x-1 && me.transform.position.y<before.y+.25f,"miss travels without damage or rebound");
            Arrange(3.15f);var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=arena+Vector3.up+Vector3.forward*1.45f;
            wall.transform.localScale=new Vector3(3,3,.2f);Physics.SyncTransforms();
            yield return Charge(1);hp=target.Health.Value;Release(Vector3.forward);yield return Idle();
            Check(target.Health.Value==hp && me.transform.position.z<arena.z+1.3f,"solid wall stops travel and prevents through-wall damage");
            Destroy(wall);yield return null;
            Arrange(8);
            var upward=new Vector3(.0f,.55f,1).normalized;
            yield return Charge(1,false,upward);
            before=me.transform.position;Release(upward);
            Check(Vector3.Dot(me.Sword.Value.Aim,upward)>.999f,"sword preserves release pitch");
            yield return Until(()=>me.transform.position.y>before.y+.55f,"ascending tier I lunge");
            yield return Idle();
            Arrange(3.15f);other.TeleportOwnerClientRpc(Ground(arena));me.TeleportOwnerClientRpc(Ground(arena+Vector3.left*3));hp=target.Health.Value;
            Signal("remote-turn");yield return Until(()=>Signalled("remote-hit"),"non-host attack");
            Check(target.Health.Value<hp,"remote owner's charge and lunge damage server target");
            foreach(var enemy in Living()) enemy.TakeDamage(10000,me);
            yield return Until(()=>run.FloorCleared && run.Phase.Value==RunPhase.Sanctuary,"normal boss room clearance");
            me.AdvanceSword();yield return Until(()=>me.Evolution.Value==2,"tier II normal development");
            Signal("advance-remote-katana");
            yield return Until(()=>other.Evolution.Value==2,"remote owner advances through normal development");
            var forLux=Array.FindIndex(session.Catalog.Stars,a=>a && a.Spec.Kind==ItemKind.Star && a.Spec.Attribute==AttributeKind.Lux && a.Spec.Power>=3);
            Check(forLux>=0 && me.TryAdminGiveStar(forLux,1,-1,out _),"Lux field fixture available");
            var star=me.Inventory.Last();me.MoveItem(star.InstanceId,0,0,true);yield return Until(()=>me.MaxFlow>=80,"expand mana with actual field");me.Recover(1);
            yield return CollectRewards();
            me.TeleportOwnerClientRpc(world.PortalPosition);
            Check(run.NextSector(me),"real portal advances to second floor");
            yield return Until(()=>run.Sector.Value==2 && run.Phase.Value!=RunPhase.Arrival,"second floor arrival");
            yield return CloseInventory();
            yield return Until(()=>world.RoomAt(other.transform.position,3)==0,"remote owner reaches second floor start");
            Check(run.Phase.Value==RunPhase.Sanctuary && world.RoomAt(me.transform.position,3)==0,
                "both players arrive in the starting room without triggering the next boss");
            int treasure=world.Layout.Treasure;
            Log("Floor two entry: "+run.Phase.Value+", active room "+run.ActiveRoom.Value+", players "+
                world.RoomAt(me.transform.position,3)+"/"+world.RoomAt(other.transform.position,3)+", treasure "+treasure+", boss "+world.Layout.End);
            me.TeleportOwnerClientRpc(Ground(world.Position(treasure)));
            Log("Treasure visit: host in "+world.RoomAt(me.transform.position,3)+", active mask "+run.ActiveEncounters.Value+
                ", pending reward "+run.RewardsPending+", cleared mask "+run.ClearedRooms.Value);
            yield return Until(()=>run.IsCleared(treasure) && me.CanAdvanceSword,"normal second floor treasure visit");
            Check(!run.FloorCleared,"Shadow upgrade is offered before the second floor boss");
            room=world.Layout.Rooms.ToList().FindIndex(r=>r.Kind==RoomKind.Combat);
            arena=world.FindOpenPoint(room,world.Position(room),.8f);me.TeleportOwnerClientRpc(Ground(arena));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat && Living().Length>1,"second floor combat");
            yield return VerifyKatanaBlink();
            Arrange(.85f);
            var secondTarget=Living()[1];
            yield return Charge(2);mana=me.Flow.Value;hp=target.Health.Value;Release(Vector3.forward);
            Check(Mathf.Abs(me.Flow.Value-(mana-80))<.05f,"two prepared charges spend 80 on one release");
            var first=me.Sword.Value;
            PlaceTarget(secondTarget,first.BlinkDestination+first.Aim*1.35f);
            float secondHp=secondTarget.Health.Value;
            yield return Until(()=>me.Sword.Value.Action==SwordAction.Thrust && me.Sword.Value.Combo==1,"second thrust runs automatically");
            var second=me.Sword.Value;
            Check(target.Health.Value<hp && secondTarget.Health.Value==secondHp,"first blink hits only its own target");
            yield return Idle();
            Check(second.Blink && Vector3.Dot(second.Origin-first.Origin,first.Aim)>first.Travel-.25f,
                "second blink starts at the first landing");
            Check(target.Health.Value<hp && secondTarget.Health.Value<secondHp,"both blink paths damage their own targets");
            me.Recover(1);yield return Charge(1);me.Flow.Value=39;Release(Vector3.forward);
            Check(me.Sword.Value.Action==SwordAction.Idle && Mathf.Abs(me.Flow.Value-39)<.01f,"release below 40 cancels without spending");
            foreach(var enemy in Living()) enemy.TakeDamage(10000,me);yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary,"room cleared");
            me.TeleportOwnerClientRpc(Ground(world.Position(treasure)));yield return Until(()=>me.CanAdvanceSword,"second floor treasure unlocks Shadow");
            me.AdvanceSword();yield return Until(()=>me.HasShadow,"normal Shadow development");
            yield return CollectRewards();
            yield return CloseInventory();
            room=run.FloorCleared ? Enumerable.Range(1,world.Layout.Rooms.Count-1).First(i=>world.Layout.Rooms[i].Kind==RoomKind.Combat && !run.IsCleared(i)) : world.Layout.End;
            arena=world.FindOpenPoint(room,world.Position(room),.8f);me.TeleportOwnerClientRpc(Ground(arena));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat && Living().Length>1,"Shadow encounter on second floor");
            Arrange(.85f);
            secondTarget=Living()[1];
            yield return Charge(2);mana=me.Flow.Value;hp=target.Health.Value;var groupCost=me.SwordCost;
            Release(Vector3.forward);Check(Mathf.Abs(me.Flow.Value-(mana-groupCost))<.05f,"two player thrusts and their two shadows share one debit of "+groupCost);
            var shadowFirst=me.Sword.Value;
            PlaceTarget(secondTarget,shadowFirst.BlinkDestination+shadowFirst.Aim*1.35f);
            secondHp=secondTarget.Health.Value;
            yield return Until(()=>me.SwordEchoes.Count==2,"two recorded strokes scheduled");
            float beforeEcho=me.Flow.Value;
            float firstAfterPlayer=target.Health.Value,secondAfterPlayer=secondTarget.Health.Value;
            var landed=me.transform.position;
            yield return Until(()=>me.SwordEchoes.Count==0,"two recorded strokes finish");
            Check(firstAfterPlayer<hp && secondAfterPlayer<secondHp && target.Health.Value<firstAfterPlayer &&
                secondTarget.Health.Value<secondAfterPlayer && me.Flow.Value>=beforeEcho,
                "both shadow blinks repeat their recorded paths without another debit");
            Check(Vector2.Distance(new Vector2(landed.x,landed.z),new Vector2(me.transform.position.x,me.transform.position.z))<.22f,
                "echo does not move the player");
            me.MoveItem(star.InstanceId,0,0,false);yield return Until(()=>Mathf.Abs(me.Stats.Lux-5)<.01f,"baseline Lux restored");
            Arrange(.95f,Vector3.right);yield return Charge(1,direction:Vector3.right);mana=me.Flow.Value;hp=target.Health.Value;Release(Vector3.right);
            Check(Mathf.Abs(me.Flow.Value-(mana-50))<.05f,"Lux 5 charges exactly 50 for player and shadow");
            var playerStroke=me.Sword.Value;yield return Idle();
            Check(me.SwordEchoes.Count==1 && Math.Abs(me.SwordEchoes[0].Began-playerStroke.Began-playerStroke.Duration-1)<.001,"echo scheduled one second after the completed thrust");
            float afterPlayer=target.Health.Value,flowBeforeEcho=me.Flow.Value;
            yield return Until(()=>target.Health.Value<afterPlayer,"shadow contact");
            Check(Mathf.Abs((hp-afterPlayer)-(afterPlayer-target.Health.Value))<.05f && me.Flow.Value>=flowBeforeEcho,"shadow repeats damage with no second debit");
            yield return Until(()=>me.SwordEchoes.Count==0,"final echo finishes its visible stroke");
            yield return VerifyWorms();
            Signal("done");yield return Until(()=>Signalled("observer-verified"),"client presentation checks");yield return Wait(.3f);
        }
        IEnumerator VerifyKatanaBlink()
        {
            Arrange(.75f);
            var second=Living()[1];
            PlaceTarget(second,arena+Vector3.forward*1.65f+Vector3.right*1.20f);
            float firstHp=target.Health.Value,secondHp=second.Health.Value;
            yield return Charge(1);
            Release(Vector3.forward);
            var stroke=me.Sword.Value;
            float previous=Vector3.Dot(me.transform.position-stroke.Origin,stroke.Aim),largest=0;
            while(me.Sword.Value.Action==SwordAction.Thrust)
            {
                float current=Vector3.Dot(me.transform.position-stroke.Origin,stroke.Aim);
                largest=Mathf.Max(largest,current-previous);
                previous=current;
                yield return null;
            }
            float damage=me.WeaponImpact(true).Evaluate(me.Stats);
            Check(stroke.Blink && stroke.Travel>1.8f && largest>stroke.Travel*.85f,
                "katana crosses nearly its whole path in one frame ("+largest.ToString("F2")+")");
            Check(Mathf.Abs(firstHp-target.Health.Value-damage)<.1f &&
                Mathf.Abs(secondHp-second.Health.Value-damage)<.1f,"one blink cuts each of two targets once");

            Arrange(8);
            yield return Charge(1);
            double until=me.CombatTime+4*me.SwordChargeTime;
            while(me.CombatTime<until)
            {
                me.HandleSwordButtons(false,true,false,false,Vector3.forward);
                yield return null;
            }
            me.Flow.Value=200;
            Check(me.SwordCharges==3,"overcharging with five affordable strokes caps the HUD at three");
            Vector3 up=new Vector3(0,.6f,1).normalized;
            Release(up);
            Check(me.Sword.Value.Remaining==3 && Mathf.Abs(me.Flow.Value-80)<.01f,"two bonus blinks cost exactly three charges");
            float startHeight=me.transform.position.y;
            yield return Until(()=>me.transform.position.y>startHeight+1,"first blink follows upward pitch");
            yield return Until(()=>me.Sword.Value.Combo==2,"third blink executes");
            yield return Idle();

            Arrange(8);
            yield return Charge(1);
            Vector3 down=new Vector3(.17f,-.70f,1).normalized;
            double deadline=me.CombatTime+1;
            while(Vector3.Dot(me.Sword.Value.Aim,down)<.998f)
            {
                if(me.CombatTime>=deadline) throw new Exception("charged sword did not follow changed sightline");
                me.HandleSwordButtons(false,true,false,false,down);
                yield return null;
            }
            me.TeleportOwnerClientRpc(Ground(arena)+Vector3.up*4);
            Release(down);
            var descending=me.Sword.Value;
            Check(descending.Blink && Vector3.Dot(descending.Aim,down)>.998f && descending.BlinkDestination.y<descending.Origin.y-1.4f,
                "changing aim during charge produces a downward blink from the air");
            yield return Idle();

            Arrange(2.1f);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position=Ground(arena)+Vector3.up+Vector3.forward*1.35f;
            wall.transform.localScale=new Vector3(3,3,.2f);
            Physics.SyncTransforms();
            firstHp=target.Health.Value;
            yield return Charge(1);
            Release(Vector3.forward);
            yield return Idle();
            Check(target.Health.Value==firstHp && me.transform.position.z<wall.transform.position.z-.2f,
                "solid wall truncates the blink and shields targets behind it");
            Destroy(wall);yield return null;

            Arrange(1.08f);
            var remoteStart=Ground(arena);
            other.TeleportOwnerClientRpc(remoteStart);
            other.Recover(1);
            me.TeleportOwnerClientRpc(Ground(arena+Vector3.left*3));
            yield return Until(()=>Vector3.Distance(other.transform.position,remoteStart)<.2f,"remote reaches blink fixture");
            firstHp=target.Health.Value;
            Signal("remote-blink");
            yield return Until(()=>other.Sword.Value.Action==SwordAction.Thrust && other.Sword.Value.Blink,"server sees remote blink");
            var remote=other.Sword.Value;
            yield return Until(()=>Signalled("remote-blink-owner") && target.Health.Value<firstHp &&
                Vector3.Dot(other.transform.position-remote.Origin,remote.Aim)>remote.Travel-.25f,
                "remote lands at server destination and damages crossed target");
            Check(remote.Travel>1.8f,"remote blink reached its full server-approved route and cut the target");
        }
        IEnumerator VerifyWorms()
        {
            Arrange(7);
            Signal("worm-fixtures");
            var world=SectorWorld.Instance;
            foreach(var kind in new[]{EnemyArchetype.InfectedWyrm,EnemyArchetype.DrillWorm})
            {
                Vector3 origin=world.FindOpenPoint(world.RoomAt(arena),arena+Vector3.forward*5,1.2f);
                var worm=Instantiate(session.EnemyPrefab,origin,Quaternion.identity).GetComponent<AstralEnemy>();
                worm.RoleIndex=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==kind);
                worm.HomeZoneIndex=world.RoomAt(arena);worm.NetworkObject.Spawn();
                if(kind==EnemyArchetype.InfectedWyrm)
                {
                    yield return Until(()=>worm.transform.position.y-world.HeightAt(worm.transform.position)>.85f,"fungal wyrm rises above terrain");
                    Check(worm.GetComponent<CharacterController>().enabled,"airborne wyrm keeps a damageable body");
                    yield return Until(()=>Signalled("saw-flying-wyrm"),"client sees the moving airborne wyrm");
                }
                else
                {
                    for(int pass=1;pass<=3;pass++)
                    {
                        yield return Until(()=>worm.Attack.Value.DrillPass==pass && worm.transform.position.y<world.HeightAt(worm.transform.position)-1.8f,"burrow before pass "+pass);
                        yield return Until(()=>worm.Attack.Value.DrillPass==pass && worm.Attack.Value.Phase==EnemyAttackPhase.Executing && worm.transform.position.y>world.HeightAt(worm.transform.position)+.35f,"breach "+pass);
                        Check(worm.Telegraph.Value,"breach "+pass+" has a visible warning");
                    }
                    yield return Until(()=>worm.Attack.Value.Phase==EnemyAttackPhase.Recovery,"third breach enters recovery");
                    yield return Until(()=>Signalled("saw-drill-series"),"client sees three marked eruptions");
                }
                worm.NetworkObject.Despawn();
            }
        }
        IEnumerator FightLiveOpponent()
        {
            var enemy=Living().OrderBy(e=>e.Spec.HoverHeight).ThenBy(e=>(e.transform.position-me.transform.position).sqrMagnitude).First();
            var toward=enemy.transform.position-me.transform.position;toward.y=0;
            me.TeleportOwnerClientRpc(Ground(enemy.transform.position-toward.normalized*1.45f));
            float hp=enemy.Health.Value;double end=me.CombatTime+4;
            while(enemy && enemy.IsSpawned && enemy.Health.Value>=hp && me.CombatTime<end)
            {
                var aim=enemy.ClosestDamageCenter(me.transform.position)-me.transform.position;aim.y=0;
                me.HandleSwordButtons(true,false,false,false,aim.normalized);yield return null;
            }
            Check(!enemy || !enemy.IsSpawned || enemy.Health.Value<hp,"ordinary held attack hits a live AI opponent before arranging test targets");
            yield return Idle();yield return Wait(.65f);
        }
        IEnumerator Client()
        {
            Camera.main.GetComponent<OrbitCamera>().Target=other.transform;
            yield return Until(()=>RunDirector.Instance.Phase.Value==RunPhase.Combat,"observer enters ordinary encounter");
            Signal("observer-ready");
            yield return Until(()=>Signalled("remote-turn"),"host tier I checks",70);
            yield return Wait(.3f);Vector3 before=me.transform.position;yield return Charge(1);Release(Vector3.forward);
            yield return Until(()=>me.Sword.Value.Hit,"remote sees confirmed hit");
            yield return Wait(.07f);
            Check(me.transform.position.y>before.y+.2f,"non-host owner receives upward recoil");
            Signal("remote-hit");
            yield return Until(()=>Signalled("advance-remote-katana"),"host clears the first floor");
            yield return Until(()=>me.CanAdvanceSword,"normal katana upgrade is also offered to the client");
            me.AdvanceSword();
            yield return Until(()=>me.HasKatana,"remote owner equips the katana");
            bool testedRemoteBlink=false,sawFlight=false,watchWorms=false;
            int drillMarkers=0,drillBreaches=0;
            const int allPasses=(1<<1)|(1<<2)|(1<<3);
            while(!Signalled("done"))
            {
                if(!testedRemoteBlink && Signalled("remote-blink"))
                {
                    yield return Charge(1);
                    Release(Vector3.forward);
                    yield return Until(()=>me.Sword.Value.Blink,"remote receives blink stroke");
                    var blink=me.Sword.Value;
                    yield return Until(()=>Vector3.Dot(me.transform.position-blink.Origin,blink.Aim)>blink.Travel-.25f,"remote owner lands");
                    testedRemoteBlink=true;
                    Signal("remote-blink-owner");
                }
                else if(me.PendingReward.Value>0 && me.RewardIndices.Length>0) me.TakeReward(me.RewardIndices[0]);
                else if(AstralHUD.CapturesInput) session.GetComponent<AstralHUD>().SetBoardOpen(false);
                if(!watchWorms) watchWorms=Signalled("worm-fixtures");
                if(watchWorms && (!sawFlight || drillBreaches!=allPasses || drillMarkers!=allPasses))
                {
                    foreach(var worm in Living())
                    {
                        float clearance=worm.transform.position.y-SectorWorld.Instance.HeightAt(worm.transform.position);
                        if(!sawFlight && worm.Spec.Archetype==EnemyArchetype.InfectedWyrm && clearance>.8f)
                        { sawFlight=true;Signal("saw-flying-wyrm"); }
                        var attack=worm.Attack.Value;
                        if(worm.Spec.Archetype!=EnemyArchetype.DrillWorm || attack.DrillPass==0) continue;
                        if(worm.Telegraph.Value && attack.Phase==EnemyAttackPhase.Windup && clearance<-1)
                            drillMarkers|=1<<attack.DrillPass;
                        if(attack.Phase==EnemyAttackPhase.Executing && clearance>.23f)
                            drillBreaches|=1<<attack.DrillPass;
                    }
                    if(drillBreaches==allPasses && drillMarkers==allPasses) Signal("saw-drill-series");
                }
                yield return null;
            }
            Log("Observed cuts "+string.Join(",",cuts)+" / thrusts "+observedThrusts.Count+" / sheathed "+observedSheath+" / echo "+observedEcho+" at "+echoDelay+" / tips "+string.Join(", ",firstTip)+" -> "+string.Join(", ",lastTip));
            Check(cuts.SetEquals(new[]{0,1,2}) && observedThrusts.Count>=5,"observer sees each ordinary path and transmitted thrusts");
            Check(lastTip[0].x-firstTip[0].x>.55f && firstTip[1].x-lastTip[1].x>.55f && firstTip[2].y-lastTip[2].y>.55f,"rendered tip moves right, left, then down on the observer");
            Check(observedSheath,"observer sees blade fully seated in separate saya");
            Check(sawFlight && drillMarkers==allPasses && drillBreaches==allPasses,"remote sees fungal flight and three distinct drill warnings and breaches");
            Check(shadowPhotographed,"shadow is visible in "+visibleShadowPixels+" pixels of the observer's world camera");
            Check(observedEcho && echoDelay>=.96 && echoDelay<1.42,"separate shadow rendered on observer after "+echoDelay.ToString("0.000")+"s");
            Signal("observer-verified");
        }
    }
}
