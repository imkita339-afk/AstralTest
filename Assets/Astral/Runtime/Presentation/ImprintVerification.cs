#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Start two development players with -astral-imprint-check host|client <fresh shared directory>.
    [DefaultExecutionOrder(80)]
    internal sealed class ImprintVerification : MonoBehaviour
    {
        bool host;
        string directory;
        Vector3 center;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-astral-imprint-check");
            if(at<0 || at+2>=args.Length) return;
            var check=new GameObject("Imprint playtest").AddComponent<ImprintVerification>();
            check.host=args[at+1]=="host";
            check.directory=args[at+2];
            Directory.CreateDirectory(check.directory);
        }

        IEnumerator Start()
        {
            double deadline=Time.realtimeSinceStartupAsDouble+150;
            Debug.developerConsoleVisible=false;
            var scenario=Exercise();
            while(true)
            {
                try
                {
                    if(Time.realtimeSinceStartupAsDouble>deadline) throw new TimeoutException("Imprint playtest at "+stage);
                    if(File.Exists(Signal(host ? "client.failed" : "host.failed"))) throw new InvalidOperationException("Peer ended its playtest early");
                    if(!scenario.MoveNext()) break;
                }
                catch(Exception error) { File.WriteAllText(Signal(host ? "host.failed" : "client.failed"),error.Message);Debug.LogException(error);Application.Quit(1);yield break; }
                yield return scenario.Current;
            }
            Debug.Log("IMPRINT PLAYTEST PASSED");
            Application.Quit(0);
        }

        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("IMPRINT PASS "+message);
        }
        string Signal(string name) => Path.Combine(directory,name);
        Vector3 Point(float x,float z) => SectorWorld.Instance.SurfacePoint(center+new Vector3(x,0,z),.04f);

        AstralEnemy Spawn(EnemyArchetype kind,Vector3 position)
        {
            var session=AstralSession.Instance;
            var enemy=Instantiate(session.EnemyPrefab,position,Quaternion.identity).GetComponent<AstralEnemy>();
            enemy.RoleIndex=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==kind);
            enemy.HomeZoneIndex=0;
            enemy.NetworkObject.Spawn();
            enemy.TrainingTarget.Value=true;
            enemy.Health.Value=enemy.HealthCap.Value=1000;
            Physics.SyncTransforms();
            return enemy;
        }


        string stage="session";
        void Stage(string value) { stage=value; Debug.Log("IMPRINT CHECK "+value); }
        Transform View(AstralPlayer p,int slot=0) => GameObject.Find(p.ImprintSummons[slot].Kind+" / "+p.NetworkObjectId)?.transform;

        Camera clipCamera;
        RenderTexture clipTarget;
        Texture2D clipFrame;
        string clipDirectory;
        float clipStart,clipLength,clipNext;
        int frameNumber;
        LineRenderer sampledLash;
        float contactError=-1;

        void Record(string name,Vector3 focus,Vector3 offset,float fov,float seconds)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if(!clipCamera)
            {
                clipCamera=new GameObject("Attack playback camera").AddComponent<Camera>();
                CopyReviewCamera(clipCamera);
                clipTarget=new RenderTexture(800,512,24); clipTarget.Create(); clipCamera.targetTexture=clipTarget;
                clipFrame=new Texture2D(800,512,TextureFormat.RGB24,false);
            }
            clipCamera.transform.position=focus+offset; clipCamera.transform.LookAt(focus);
            clipCamera.fieldOfView=fov; clipCamera.aspect=800f/512;
            clipDirectory=Directory.CreateDirectory(Signal(name+"-frames")).FullName;
            clipStart=Time.unscaledTime; clipLength=seconds; clipNext=0; frameNumber=0;
        }
        void LateUpdate()
        {
            if(sampledLash && contactError<0)
            {
                var p=AstralPlayer.Local; var lash=p.VisibleLash;
                float phase=lash.Side==0 ? 0 : (float)(p.CombatTime-lash.Started)/lash.Duration;
                if(phase>.27f && phase<.65f)
                {
                    contactError=0;
                    var socket=p.ImprintSpec.Handle(p.ImprintNode.Value).Socket;
                    for(int i=0;i<sampledLash.positionCount;i++)
                    {
                        var contact=ImprintMotion.Rope(p.transform.position,lash,phase,i/(sampledLash.positionCount-1f),socket);
                        contactError=Mathf.Max(contactError,Vector3.Distance(sampledLash.GetPosition(i),contact));
                    }
                }
            }
            if(clipDirectory==null) return;
            float t=Time.unscaledTime-clipStart;
            if(t>clipLength) { clipDirectory=null; return; }
            if(t<clipNext) return;
            clipNext=t+1/30f;
            var old=RenderTexture.active;
            try
            {
                clipCamera.Render(); RenderTexture.active=clipTarget;
                clipFrame.ReadPixels(new Rect(0,0,800,512),0,0); clipFrame.Apply();
                File.WriteAllBytes(Path.Combine(clipDirectory,frameNumber.ToString("D3")+"-"+Mathf.RoundToInt(t*1000)+".jpg"),clipFrame.EncodeToJPG(90));
                frameNumber++;
            }
            finally { RenderTexture.active=old; }
        }
        void OnDestroy()
        {
            if(clipCamera) Destroy(clipCamera.gameObject);
            if(clipTarget) { clipTarget.Release(); Destroy(clipTarget); }
            if(clipFrame) Destroy(clipFrame);
        }

        static void CopyReviewCamera(Camera cam)
        {
            var source=Camera.main;
            cam.CopyFrom(source); cam.enabled=false; cam.nearClipPlane=.06f;
            if(source.TryGetComponent<AstralPostProcessing>(out var fx) && fx.enabled)
            {
                var copy=cam.gameObject.AddComponent<AstralPostProcessing>();
                copy.Bloom=fx.Bloom; copy.BloomThreshold=fx.BloomThreshold; copy.Vignette=fx.Vignette;
            }
        }

        void Capture(string name,Vector3 focus,Vector3 offset,float fov=34)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go=new GameObject("Imprint review camera"); var cam=go.AddComponent<Camera>();
            CopyReviewCamera(cam); cam.fieldOfView=fov;
            go.transform.position=focus+offset; go.transform.LookAt(focus);
            var target=RenderTexture.GetTemporary(1120,720,24);
            var old=RenderTexture.active; var img=new Texture2D(1120,720,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=target; cam.aspect=1120f/720; cam.Render(); RenderTexture.active=target;
                img.ReadPixels(new Rect(0,0,1120,720),0,0); img.Apply();
                File.WriteAllBytes(Signal(name+".png"),img.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture=null; RenderTexture.active=old; RenderTexture.ReleaseTemporary(target); Destroy(img); Destroy(go);
            }
        }

        void CaptureInShade(Vector3 focus,Vector3 offset)
        {
            var lights=FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.enabled).ToArray();
            var levels=lights.Select(l=>l.intensity).ToArray();
            var ambient=RenderSettings.ambientLight; var mode=RenderSettings.ambientMode;
            float reflections=RenderSettings.reflectionIntensity;
            try
            {
                foreach(var light in lights) light.intensity*=.13f;
                RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight=new Color(.12f,.12f,.16f); RenderSettings.reflectionIntensity=.16f;
                Capture("Guardian-shade",focus,offset,37);
            }
            finally
            {
                for(int i=0;i<lights.Length;i++) lights[i].intensity=levels[i];
                RenderSettings.ambientLight=ambient; RenderSettings.ambientMode=mode; RenderSettings.reflectionIntensity=reflections;
            }
        }

        static void CheckPlinth(Transform root,float expected)
        {
            var skin=root.GetComponentInChildren<SkinnedMeshRenderer>(); var mesh=new Mesh();
            skin.BakeMesh(mesh);
            var points=mesh.vertices.Select(p=>skin.transform.TransformPoint(p)).ToArray();
            float floor=points.Min(p=>p.y), ceiling=points.Max(p=>p.y);
            int feet=points.Count(p=>p.y<floor+.11f);
            Check(Mathf.Abs(floor-root.position.y)<.085f && Mathf.Abs((ceiling-floor)-expected)<.13f && feet>points.Length*.025f,
                "posed sentry has a broad base at ground and stands "+(ceiling-floor).ToString("F2")+" m high");
            var crown=skin.bones.Single(b=>b.name=="Crown");
            var rest=crown.rotation; var indices=mesh.triangles;
            try
            {
                foreach(int angle in new[]{90,180})
                {
                    crown.rotation=Quaternion.AngleAxis(angle,root.up)*rest;
                    skin.BakeMesh(mesh);
                    var turned=mesh.vertices.Select(p=>skin.transform.TransformPoint(p)).ToArray();
                    float stretched=0,baseTravel=0,crownTravel=0;
                    for(int i=0;i<indices.Length;i++)
                    {
                        int a=indices[i],b=indices[i%3==2 ? i-2 : i+1];
                        stretched=Mathf.Max(stretched,Mathf.Abs(Vector3.Distance(points[a],points[b])-Vector3.Distance(turned[a],turned[b])));
                        float delta=Vector3.Distance(points[a],turned[a]);
                        if(points[a].y<floor+.065f) baseTravel=Mathf.Max(delta,baseTravel);
                        if(points[a].y>floor+expected*.5f) crownTravel=Mathf.Max(delta,crownTravel);
                    }
                    Check(indices.Length>300 && stretched<.0015f && baseTravel<.001f && crownTravel>.12f,
                        root.name+" turns "+angle+" degrees with stationary base and rigid triangles, max stretch "+stretched.ToString("F5")+" m");
                }
            }
            finally { crown.rotation=rest; Destroy(mesh); }
        }

        static LineRenderer CheckHandle(AstralPlayer player)
        {
            var kind=player.ImprintNode.Value; var handle=player.ImprintSpec.Handle(kind);
            var line=player.GetComponentsInChildren<LineRenderer>().Single(r=>r.name=="Energy rope");
            var model=line.transform.parent.Find(kind+"Seal");
            var marker=model ? model.GetComponentsInChildren<Transform>().Single(t=>t.name=="LashSocket") : null;
            Check(marker && model.gameObject.activeInHierarchy && model.GetComponentInChildren<MeshRenderer>().sharedMaterial==player.ImprintSpec.Finish &&
                Vector3.Distance(line.GetPosition(0),marker.position)<.018f && Vector3.Distance(model.TransformPoint(handle.Socket),marker.position)<.001f,
                kind+" equips its new mesh, cord attached to its own outlet");
            return line;
        }

        IEnumerator CordAndPortraits(AstralPlayer player)
        {
            var spec=player.ImprintSpec;
            Check(spec.Handles.Length==6 && spec.Handles.Select(h=>h.Model).Distinct().Count()==6,"six distinct playable hand seals");
            foreach(var model in spec.SummonModels.Where(m=>m))
            {
                var mat=model.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
                Check(mat.IsKeywordEnabled("_EMISSION") && mat.GetTexture("_EmissionMap") && mat.GetColor("_EmissionColor").maxColorComponent>1,
                    model.name+" has textured HDR eyes and nebula");
            }
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                for(int i=0;i<spec.Handles.Length;i++)
                {
                    var kind=(ImprintKind)i;
                    RenderTexture portrait=null;
                    while(!portrait) { portrait=WeaponPortraits.Imprint(spec,kind) as RenderTexture; yield return null; }
                    var old=RenderTexture.active;
                    var img=new Texture2D(portrait.width,portrait.height,TextureFormat.RGBA32,false);
                    try
                    {
                        RenderTexture.active=portrait; img.ReadPixels(new Rect(0,0,img.width,img.height),0,0); img.Apply();
                        File.WriteAllBytes(Signal("Seal-"+kind+".png"),img.EncodeToPNG());
                    }
                    finally { RenderTexture.active=old; Destroy(img); }
                }
            }
            yield return new WaitForSeconds(.65f);
            var line=CheckHandle(player);
            int tip=line.positionCount-1;
            var start=line.GetPosition(0); var end=line.GetPosition(tip);
            float drop=start.y-end.y, floor=SectorWorld.Instance.HeightAt(end);
            Check(drop>.43f && end.y>=floor-.045f && end.y<floor+.18f,"idle cord hangs from the hand to the floor, drop "+drop.ToString("F2")+" m");
            var focus=player.transform.position+Vector3.up*.80f;
            var offset=player.transform.right*2.35f+player.transform.forward*2.70f+Vector3.up*.72f;
            Capture("Cord-idle",focus,offset,37);
            Record("Cord",focus+Vector3.right*.46f,offset*1.10f,40,1.67f);
            var body=player.GetComponent<CharacterController>(); double since=player.CombatTime;
            float lag=0;
            while(player.CombatTime-since<.34)
            {
                body.Move(Vector3.right*3*Time.deltaTime);
                yield return null;
                lag=Mathf.Max(lag,(line.GetPosition(0)-start).x-(line.GetPosition(tip)-end).x);
            }
            Check(lag>.12f,"the free end lags a moving hand by "+lag.ToString("F2")+" m");
            Vector3 movingTip=line.GetPosition(tip);
            yield return new WaitForSeconds(.24f);
            Check(Vector3.Distance(line.GetPosition(tip),movingTip)>.025f,"cord keeps swinging after the hand stops");
            yield return new WaitForSeconds(.60f);
            player.TeleportOwnerClientRpc(Point(0,-3));
            yield return new WaitForSeconds(.35f);
        }

        IEnumerator SentryTurn(AstralPlayer player)
        {
            float flow=player.Flow.Value;
            player.TryAdminEquipImprint(ImprintKind.Guardian,out _); player.Flow.Value=player.MaxFlow;
            player.ImprintSpecialServerRpc(Point(.4f,.55f));
            yield return new WaitForSeconds(.7f);
            var stone=player.ImprintSummons[0];
            var right=Vector3.Cross(Vector3.up,stone.Facing);
            Vector3 focus=stone.Position+Vector3.up*.54f, offset=stone.Facing*1.92f+right*.64f+Vector3.up*.38f;
            Capture("Guardian-front",focus,offset,37);
            CaptureInShade(focus,offset);
            Record("Turn",focus,offset*1.18f,39,1.58f);
            var target=Spawn(EnemyArchetype.EnergyCube,stone.Position-stone.Facing*4.2f+right*.35f);
            yield return new WaitForSeconds(1.65f);
            var aimed=player.ImprintSummons[0];
            Check(Vector3.Angle(aimed.Facing,stone.BaseFacing)>145 && aimed.StruckAt>0 &&
                Vector3.Distance(aimed.Position,stone.Position)<.01f,"the planted Guardian turns and shoots a target behind it");
            target.NetworkObject.Despawn();
            player.TryAdminEquipImprint(ImprintKind.Familiar,out _); player.Flow.Value=flow;
            yield return null;
        }

        static void Evolve(AstralPlayer player,ImprintKind node)
        {
            RunDirector.Instance.Phase.Value=RunPhase.Sanctuary;
            player.ChooseImprint(node);
        }

        IEnumerator Exercise()
        {
            var session=AstralSession.Instance;
            session.RequestedSeed=71334; session.ForcedBiome=0;
            if(host) session.Port=7893;
            else
            {
                while(!File.Exists(Signal("port"))) yield return null;
                session.Address="127.0.0.1:"+File.ReadAllText(Signal("port"));
            }
            int attempts=session.Attempts;
            session.StartSession(host); PlayerPrefs.SetInt("Astral.Attempts",attempts);
            if(host)
            {
                File.WriteAllText(Signal("port.pending"),session.Port.ToString());
                File.Move(Signal("port.pending"),Signal("port"));
            }
            while(!AstralPlayer.Local || !AstralPlayer.Local.CanChooseWeaponAtStart) yield return null;
            var player=AstralPlayer.Local; player.ChooseStartingWeapon(WeaponForm.Imprint);
            while(!player.HasImprint || RunDirector.Players.Length!=2) yield return null;
            var world=SectorWorld.Instance;
            center=world.Position(0); var run=RunDirector.Instance;
            if(!host)
            {
                Stage("client input");
                while(!File.Exists(Signal("peer-turn"))) yield return null;
                player.PressImprint(Point(-3,-1)+Vector3.up);
                while(player.Lash.Value.Side==0) yield return null;
                Check(player.ImprintSummons.Count==0,"remote primary is a whip without a summon");
                player.ImprintSpecialServerRpc(Point(-3,-1));
                while(player.ImprintSummons.Count!=1 || !View(player)) yield return null;
                File.WriteAllText(Signal("peer-ready"),"");
                while(!File.Exists(Signal("pack"))) yield return null;
                var other=RunDirector.Players.Single(p=>p!=player);
                while(other.ImprintSummons.Count!=3 || !View(other)) yield return null;
                Check(other.ImprintSummons[0].Kind==ImprintKind.Packleader && player.ImprintSummons[0].Kind==ImprintKind.Familiar,"independent parties render on the remote peer");
                File.WriteAllText(Signal("peer-saw-pack"),"");
                while(!File.Exists(Signal("done"))) yield return null;
                yield break;
            }

            var peer=RunDirector.Players.Single(p=>p!=player);
            while(!peer.HasImprint || run.Phase.Value!=RunPhase.Sanctuary) yield return null;
            run.AdminTraining.Value=true; run.ClearedRooms.Value|=1<<world.Layout.End;
            player.TeleportOwnerClientRpc(Point(0,-3)); peer.TeleportOwnerClientRpc(Point(-4,-3));
            yield return null;
            Stage("game portraits, socket and free cord");
            var cord=CordAndPortraits(player);
            while(cord.MoveNext()) yield return cord.Current;
            Stage("Guardian rear target and eye materials");
            var turn=SentryTurn(player);
            while(turn.MoveNext()) yield return turn.Current;
            Stage("whip sweep and multiple contacts");
            Check(player.ImprintSpec.SummonModels.Count(m=>m)!=0 && !player.ImprintSpec.Summon((ImprintKind)6) &&
                !player.TryAdminEquipImprint((ImprintKind)6,out _),"retired rider is absent from both catalog and progression");
            var lashFocus=Point(.1f,-1.72f)+Vector3.up*.85f; var lashCamera=new Vector3(4.5f,3.55f,3.9f);
            Record("Whip",lashFocus,lashCamera,41,.93f);
            sampledLash=player.GetComponentsInChildren<LineRenderer>().Single(r=>r.name=="Energy rope");
            player.PressImprint(Point(0,0)+Vector3.up*.90f);
            while((player.CombatTime-player.Lash.Value.Started)/player.Lash.Value.Duration<.43) yield return null;
            Capture("Whip",lashFocus,lashCamera,41);
            while(player.CombatTime<player.Lash.Value.Started+player.Lash.Value.Duration+.23) yield return null;
            Check(contactError>=0 && contactError<.018f,"visible whip matches the damaging sweep within "+contactError.ToString("F4")+" m");
            var a=Spawn(EnemyArchetype.EnergyCube,Point(-.9f,-.2f));
            var b=Spawn(EnemyArchetype.EnergyCube,Point(1.05f,-.1f));
            player.PressImprint(Point(0,0)+Vector3.up*.90f);
            Check(a.Health.Value==1000 && b.Health.Value==1000 && player.ImprintSummons.Count==0,"primary has wind-up and does not create a summon");
            while((player.CombatTime-player.Lash.Value.Started)/player.Lash.Value.Duration<.43) yield return null;
            while(player.CombatTime<player.Lash.Value.Started+player.Lash.Value.Duration) yield return null;
            float oneHit=AstralPlayer.SealFormula.Evaluate(player.Stats);
            Check(Mathf.Abs(a.Health.Value-(1000-oneHit))<.2f && Mathf.Abs(b.Health.Value-(1000-oneHit))<.2f,
                "one sweep damages both contacted bodies exactly once ("+a.Health.Value+", "+b.Health.Value+")");
            player.ImprintSpecialServerRpc(Point(-1,-1.8f));
            Check(player.ImprintSummons.Count==1,"first special creates the tier I familiar");
            File.WriteAllText(Signal("peer-turn"),"");
            while(!File.Exists(Signal("peer-ready"))) yield return null;
            Stage("guardian posture and replant");
            run.Sector.Value=2; Evolve(player,ImprintKind.Guardian);
            Check(player.Evolution.Value==2 && player.ImprintSummons.Count==0,"Guardian evolves from tier I");
            player.Flow.Value=player.MaxFlow;
            player.ImprintSpecialServerRpc(Point(0,-1.6f));
            var anchor=player.ImprintSummons[0].Position;
            Record("Guardian",anchor+Vector3.up*.63f,new Vector3(-2.8f,.86f,-.2f),34,1.22f);
            while(player.ImprintSummons[0].StruckAt<=0 || !View(player)) yield return null;
            Check((player.ImprintSummons[0].Position-anchor).sqrMagnitude<.0001f,"Guardian aims and fires from its plinth");
            CheckPlinth(View(player),1.08f);
            CheckHandle(player);
            Capture("Guardian",anchor+Vector3.up*.63f,new Vector3(-2.8f,.86f,-.2f));
            // Put a fresh, closer decoy under the sentry only after a two-target whip sweep.
            player.PressImprint(Point(0,0)+Vector3.up*.90f);
            while(player.CombatTime<player.Lash.Value.Started+player.Lash.Value.Duration) yield return null;
            var decoy=Spawn(EnemyArchetype.EnergyCube,anchor+Vector3.right*.39f);
            double after=player.CombatTime;
            while(player.ImprintSummons[0].Action!=SummonAction.Fire || player.ImprintSummons[0].ActAt<=after) yield return null;
            var aim=player.ImprintSummons[0].To;
            var first=(aim-a.CombatCenter).sqrMagnitude<(aim-b.CombatCenter).sqrMagnitude ? a : b;
            var second=first==a ? b : a;
            Check((aim-first.CombatCenter).sqrMagnitude<.10f,"fresh whip marks take priority over a closer unmarked target");
            var saved=first.transform.position; first.transform.position=Point(10,6); Physics.SyncTransforms();
            after=player.ImprintSummons[0].ActAt;
            while(player.ImprintSummons[0].Action!=SummonAction.Fire || player.ImprintSummons[0].ActAt<=after) yield return null;
            Check((player.ImprintSummons[0].To-second.CombatCenter).sqrMagnitude<.10f,"the other body touched by the same lash also retains priority");
            decoy.NetworkObject.Despawn(); first.transform.position=saved; Physics.SyncTransforms();
            while(player.ImprintReadyAt.Value>player.CombatTime) yield return null;
            player.ImprintSpecialServerRpc(Point(2,-2));
            var placed=player.ImprintSummons[0];
            float flow=player.Flow.Value;
            player.ImprintSpecialServerRpc(Point(-2,-2));
            Check((placed.Position-anchor).sqrMagnitude>1 && player.ImprintSummons.Count==1 && placed.PlacedAt==player.ImprintSummons[0].PlacedAt &&
                flow==player.Flow.Value,"repeat special moves the same party and observes cooldown");
            Stage("vise discharge");
            run.Sector.Value=3; Evolve(player,ImprintKind.ViseWarden); player.Flow.Value=player.MaxFlow;
            player.ImprintSpecialServerRpc(Point(0,-.17f));
            while(player.ImprintSummons[0].StruckAt<=0) yield return null;
            Check(player.ImprintSummons.Count==2 && player.ImprintSummons[0].StruckAt==player.ImprintSummons[1].StruckAt,"paired statues discharge together");
            CheckPlinth(View(player),1.12f);
            CheckHandle(player);
            Stage("Bastion cover");
            player.TryAdminEquipImprint(ImprintKind.Bastion,out _); player.Flow.Value=player.MaxFlow;
            player.ImprintSpecialServerRpc(Point(0,-1.5f));
            var basePos=player.ImprintSummons[0].Position;
            peer.TeleportOwnerClientRpc(basePos+Vector3.right*.52f);
            while(Vector3.Distance(peer.transform.position,basePos)>1.1f) yield return null;
            float hp=peer.Health.Value=peer.MaxHealth;
            peer.ReceiveDamage(10,Point(2,2));
            Check(Mathf.Abs(peer.Health.Value-(hp-4.5f))<.09f && player.ImprintShell.Value==1,"Bastion covers its ally while planted");
            peer.ReceiveDamage(10,Point(2,2)); peer.ReceiveDamage(10,Point(2,2));
            Check(player.ImprintShell.Value==0,"third guarded hit releases counterwave");
            a.NetworkObject.Despawn(); b.NetworkObject.Despawn();
            Stage("three legs of Bastion hop");
            player.TeleportOwnerClientRpc(Point(0,7));
            while(player.ImprintSummons[0].Action!=SummonAction.Hop) yield return null;
            var jump=player.ImprintSummons[0]; double prior=jump.StruckAt;
            var gunTarget=Spawn(EnemyArchetype.EnergyCube,jump.To+Vector3.right*3);
            Record("Bastion",(jump.From+jump.To)*.5f+Vector3.up*1.25f,new Vector3(6.6f,1.55f,-.65f),40,1.78f);
            bool vertical=false, across=false, drop=false;
            while(player.ImprintSummons[0].Action==SummonAction.Hop)
            {
                var u=player.ImprintSummons[0]; float age=(float)(player.CombatTime-u.ActAt);
                CheckSilent(u.StruckAt==prior,"Bastion fired in flight");
                float xz=(Vector3.ProjectOnPlane(u.Position-u.From,Vector3.up)).magnitude;
                if(xz<.025f && u.Position.y>u.From.y+.16f) vertical=true;
                if(xz>.15f && Mathf.Abs(u.Position.y-(Mathf.Max(u.From.y,u.To.y)+1.55f))<.025f)
                {
                    if(!across) Capture("Bastion",u.Position+Vector3.up*.27f,new Vector3(3.1f,1.3f,-3.6f),39);
                    across=true;
                }
                if(Vector3.ProjectOnPlane(u.Position-u.To,Vector3.up).magnitude<.03f && u.Position.y>u.To.y+.08f) drop=true;
                yield return null;
            }
            Check(vertical && across && drop,"server traverses a vertical rise, level traverse and vertical drop with no shot");
            yield return null; CheckPlinth(View(player),1.42f); CheckHandle(player);
            while(player.ImprintSummons[0].StruckAt<=prior) yield return null;
            Check(player.ImprintSummons[0].Action==SummonAction.Fire && gunTarget.Health.Value<1000,"Bastion reacquires and hits the live target after settling");
            gunTarget.NetworkObject.Despawn();
            Stage("hound wind-up, evasion and hit");
            player.TeleportOwnerClientRpc(Point(0,-3)); player.TryAdminEquipImprint(ImprintKind.Hunter,out _);
            player.Flow.Value=player.MaxFlow;
            peer.TeleportOwnerClientRpc(Point(-8,-5));
            while(Vector3.Distance(peer.ImprintSummons[0].Position,Point(0,0))<7.5f) yield return null;
            var prey=Spawn(EnemyArchetype.MushroomEye,Point(0,0));
            player.ImprintSpecialServerRpc(Point(0,-1.3f));
            while(player.ImprintSummons[0].Action!=SummonAction.Bite) yield return null;
            var bite=player.ImprintSummons[0];
            CheckHandle(player);
            Check(prey.Health.Value==1000,"quarry is unharmed at bite wind-up");
            prey.transform.position=Point(3.4f,1); Physics.SyncTransforms();
            while(player.CombatTime<bite.ActAt+ImprintMotion.BiteEnd) yield return null;
            Check(prey.Health.Value==1000,"moving out of the committed bite evades it (HP "+prey.Health.Value+
                ", quarry "+prey.transform.position+", landing "+bite.To+", second caster's familiar "+peer.ImprintSummons[0].Position+")");
            while(player.ImprintSummons[0].Action!=SummonAction.Bite || player.ImprintSummons[0].ActAt==bite.ActAt) yield return null;
            var followup=player.ImprintSummons[0];
            var cameraOffset=Vector3.Cross(Vector3.up,followup.Facing)*3.40f-followup.Facing*.90f+Vector3.up*.87f;
            Record("Hunter",followup.From+followup.Facing*.45f+Vector3.up*.55f,cameraOffset,39,.84f);
            while(player.CombatTime<followup.ActAt+.30) yield return null;
            Capture("Hunter",View(player).position+Vector3.up*.52f,cameraOffset,36);
            while(prey.Health.Value>=1000) yield return null;
            while(player.CombatTime<followup.ActAt+.88f) yield return null;
            Stage("pack, remote views and recall");
            Evolve(player,ImprintKind.Packleader); player.Flow.Value=player.MaxFlow;
            player.ImprintSpecialServerRpc(Point(0,-1.5f));
            Check(player.ImprintSummons.Count==3,"the leader brings two flankers");
            File.WriteAllText(Signal("pack"),"");
            while(!File.Exists(Signal("peer-saw-pack"))) yield return null;
            CheckHandle(player);
            while(player.ImprintReadyAt.Value>player.CombatTime) yield return null;
            player.ImprintSpecialServerRpc(Point(-2,-2));
            Check(Enumerable.Range(0,3).All(i=>Vector3.Distance(player.ImprintSummons[i].Position,Point(-2,-2))<1.6f),"all three are replanted around the reticle");
            prey.NetworkObject.Despawn();
            var readyAt=player.ImprintReadyAt.Value;
            run.AdminTraining.Value=false;
            int room=Enumerable.Range(1,world.Layout.Rooms.Count-1).First(n=>!FloorLayout.IsPeaceful(world.Layout.Rooms[n].Kind) &&
                world.Layout.Rooms[n].Kind!=RoomKind.Trial && n!=world.Layout.End);
            player.TeleportOwnerClientRpc(world.InnerPoint(room,world.Position(room)));
            while((run.ActiveEncounters.Value & (1<<room))==0 || !world.InsideSeals(room,peer.transform.position)) yield return null;
            Check(player.ImprintSummons.Count==3 && peer.ImprintSummons.Count==1 && Enumerable.Range(0,3).All(i=>world.InsideSeals(room,player.ImprintSummons[i].Position)) &&
                world.InsideSeals(room,peer.ImprintSummons[0].Position) && player.ImprintReadyAt.Value==readyAt,"real encounter seal gathers both owners' parties during special cooldown");
            peer.Health.Value=0; yield return new WaitForSeconds(.25f);
            Check(peer.ImprintSummons.Count==0,"owner death dismisses the familiar");
            File.WriteAllText(Signal("done"),""); yield return new WaitForSeconds(.55f);
        }
        static void CheckSilent(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    }
}
#endif
