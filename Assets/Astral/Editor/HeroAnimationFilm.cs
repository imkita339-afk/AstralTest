using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    // Films the hero's locomotion offline with the game's own foot solver, motion events and effects:
    // idle, walk, run, start and stop, jump and dash. Every frame holds a side view and a three-quarter view.
    // Output: <folder>/<sequence>/NNN.png at 30 frames per second (folder: -heroFilm <path> or Docs/Previews/HeroFilm).
    public static class HeroAnimationFilm
    {
        const float Dt=1f/120;
        const int Size=360,Every=4;

        [MenuItem("Astral/Film hero animations")]
        public static void Film()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-heroFilm");
            string folder=option>=0 && option+1<args.Length ? args[option+1] : "Docs/Previews/HeroFilm";
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.32f,.33f,.42f);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Film ground";
            floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(400,1,400);
            var groundMaterial=CosmicVisuals.Material(new Color(.16f,.17f,.22f));floor.GetComponent<Renderer>().sharedMaterial=groundMaterial;
            var light=new GameObject("Film light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.25f;light.shadows=LightShadows.Soft;
            light.transform.rotation=Quaternion.Euler(48,-35,0);
            var camera=new GameObject("Film camera").AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.05f,.05f,.08f);camera.orthographic=true;camera.orthographicSize=1.15f;camera.nearClipPlane=.05f;camera.farClipPlane=60;
            var texture=new RenderTexture(Size,Size,24){antiAliasing=4};texture.Create();camera.targetTexture=texture;
            var view=new Texture2D(Size,Size,TextureFormat.RGB24,false);var frame=new Texture2D(Size*2,Size,TextureFormat.RGB24,false);
            var root=new GameObject("Film actor");
            var hero=new GameObject("Nebula Hero").AddComponent<NebulaHeroVisual>();
            hero.transform.SetParent(root.transform,false);hero.transform.localPosition=Vector3.up*.92f;hero.Preview=true;
            hero.Initialize(catalog.HeroAppearance);hero.enabled=false;hero.AttachPreviewLocomotion(root.transform,catalog.FootIK);
            var previousTarget=RenderTexture.active;
            float time=10;Vector3 velocity=Vector3.zero;bool airborne=false,action=false;int tick=0,shot=0;string sequence=null;
            try
            {
                Begin("idle");Hold(0,16);
                Begin("walk");Ramp(3.5f,.4f);Hold(3.5f,2.4f);
                Begin("run");Ramp(9.8f,.4f);Hold(9.8f,1.8f);
                Begin("start-stop");Hold(0,.6f);Ramp(9.8f,.35f);Hold(9.8f,.9f);Ramp(0,.25f);Hold(0,1.6f);
                Begin("jump");Hold(6,.6f);Jump(7.5f,6);Hold(6,.5f);Ramp(0,.2f);Hold(0,.8f);
                Begin("standing-jump");Hold(0,.5f);Jump(7.5f,0);Hold(0,1.2f);
                Begin("dash");Hold(6,.6f);Dash();Hold(6,.4f);Ramp(0,.25f);Hold(0,1f);
                FinishSequence();
                Debug.Log("HERO FILM DONE "+Path.GetFullPath(folder));
            }
            finally
            {
                NebulaHeroVisual.OfflineClock=null;RenderTexture.active=previousTarget;camera.targetTexture=null;texture.Release();
                UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(view);UnityEngine.Object.DestroyImmediate(frame);
                UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(floor);UnityEngine.Object.DestroyImmediate(groundMaterial);
                UnityEngine.Object.DestroyImmediate(light.gameObject);UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }

            void Begin(string name)
            {
                FinishSequence();
                sequence=Path.Combine(folder,name);
                camera.orthographicSize=name=="jump" || name=="standing-jump" ? 1.6f : 1.15f;
                Directory.CreateDirectory(sequence);
                shot=0;tick=0;
            }
            void FinishSequence()
            {
                if(sequence==null) return;
                // A shorter retake can leave numbered frames from the previous film.
                foreach(string path in Directory.EnumerateFiles(sequence,"*.png"))
                {
                    string name=Path.GetFileNameWithoutExtension(path);
                    if(int.TryParse(name,out int index) && index>=shot && name==index.ToString("000"))
                        File.Delete(path);
                }
            }
            void Step()
            {
                time+=Dt;NebulaHeroVisual.OfflineClock=time;
                root.transform.position+=velocity*Dt;Physics.SyncTransforms();
                float planar=new Vector2(velocity.x,velocity.z).magnitude;
                if(planar>.01f) root.transform.rotation=Quaternion.LookRotation(new Vector3(velocity.x,0,velocity.z));
                hero.PreviewVelocity=velocity;hero.PreviewSpeed=planar;hero.PreviewAirborne=airborne;hero.PreviewAction=action;
                hero.Tick(time,Dt);
                if(tick++%Every==0) Shoot();
            }
            void Hold(float speed,float seconds) { velocity=Vector3.forward*speed;for(float t=0;t<seconds;t+=Dt) Step(); }
            void Ramp(float speed,float seconds)
            {
                float from=velocity.z;
                for(float t=0;t<seconds;t+=Dt) { velocity=Vector3.forward*Mathf.Lerp(from,speed,Mathf.SmoothStep(0,1,t/seconds));Step(); }
                velocity=Vector3.forward*speed;
            }
            void Jump(float up,float forward)
            {
                const float gravity=-22;
                hero.PreviewJump();airborne=true;velocity=new Vector3(0,up,forward);
                while(true)
                {
                    velocity.y+=gravity*Dt;
                    if(root.transform.position.y+velocity.y*Dt<=0) break;
                    Step();
                }
                float impact=-velocity.y;var p=root.transform.position;p.y=0;root.transform.position=p;
                airborne=false;velocity=Vector3.forward*forward;hero.PreviewLand(impact);
            }
            void Dash()
            {
                velocity=Vector3.forward*23;action=true;airborne=true;hero.PreviewDash();
                for(float t=0;t<.24f;t+=Dt) Step();
                action=false;airborne=false;velocity=Vector3.forward*6;
            }
            void Shoot()
            {
                Vector3 centre=new Vector3(root.transform.position.x,.78f+root.transform.position.y*.78f,root.transform.position.z);
                Render(centre+new Vector3(6,.5f,0),centre,0);
                Render(centre+new Vector3(3.6f,1.9f,4.4f),centre,Size);
                frame.Apply();File.WriteAllBytes(Path.Combine(sequence,shot++.ToString("000")+".png"),frame.EncodeToPNG());
            }
            void Render(Vector3 from,Vector3 at,int x)
            {
                camera.transform.position=from;camera.transform.LookAt(at);camera.Render();
                RenderTexture.active=texture;view.ReadPixels(new Rect(0,0,Size,Size),0,0);view.Apply();
                frame.SetPixels(x,0,Size,Size,view.GetPixels());
            }
        }
    }
}
