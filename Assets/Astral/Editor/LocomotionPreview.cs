using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    // Offline renders exercise the real hero meshes, foot solver and particle pool without input.
    public static class LocomotionPreview
    {
        [MenuItem("Astral/Render locomotion frames")]
        public static void Render()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previousScene=EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            const int width=480,height=480;
            var sheet=new Texture2D(width*4,height*3,TextureFormat.RGB24,false);
            var texture=new RenderTexture(width,height,24){antiAliasing=4};texture.Create();
            var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Preview ground";
            floor.transform.position=new Vector3(0,-.5f,0);floor.transform.localScale=new Vector3(200,1,200);
            var groundMaterial=CosmicVisuals.Material(new Color(.07f,.09f,.14f));floor.GetComponent<Renderer>().sharedMaterial=groundMaterial;
            var light=new GameObject("Preview light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.4f;light.transform.rotation=Quaternion.Euler(45,-30,0);
            var camera=new GameObject("Preview camera").AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=CosmicVisuals.Background;camera.orthographic=true;camera.orthographicSize=1.3f;camera.targetTexture=texture;
            var root=new GameObject("Preview actor");var hero=new GameObject("Nebula Hero").AddComponent<NebulaHeroVisual>();
            hero.transform.SetParent(root.transform,false);hero.transform.localPosition=Vector3.up*.92f;hero.Preview=true;hero.Initialize(catalog.HeroAppearance);hero.enabled=false;
            var ik=root.AddComponent<ProceduralFootIK>();ik.AutomaticUpdate=false;
            var silhouette=hero.transform.Find("Nebula silhouette");
            ik.Initialize(root.transform,catalog.FootIK,new[]{
                new FootRig{Foot=silhouette.Find("Floating foot 0"),Home=new Vector3(-NebulaHeroVisual.FootSpread,.18f,.1f),StepGroup=0},
                new FootRig{Foot=silhouette.Find("Floating foot 1"),Home=new Vector3(NebulaHeroVisual.FootSpread,.18f,.1f),StepGroup=1}});
            var effects=root.AddComponent<LocomotionEffects>();effects.Initialize();
            ik.FootPlanted+=(point,normal)=>effects.Step(point,normal,Vector3.forward*7);
            var ps=root.GetComponentInChildren<ParticleSystem>();
            // The hero also contains ambient dust; select the movement emitter explicitly.
            ps=root.transform.Find("Movement stardust").GetComponent<ParticleSystem>();
            Physics.SyncTransforms();
            RenderTexture previous=RenderTexture.active;
            try
            {
                float time=0;const float dt=1f/120;
                for(int row=0;row<2;row++)
                {
                    root.transform.position=Vector3.zero;ik.ResetFeet();ps.Clear();
                    for(int i=0;i<120;i++) Advance(false);
                    if(row==1) effects.Dash(hero.transform.position,Vector3.forward);
                    int interval=row==0 ? 8 : 5;
                    for(int column=0;column<4;column++)
                    {
                        for(int i=0;i<interval;i++) Advance(row==1);
                        camera.orthographicSize=row==0 ? 1.3f : 1.65f;
                        Vector3 center=root.transform.position+Vector3.up*.8f-(row==1 ? Vector3.forward*.8f : Vector3.zero);
                        camera.transform.position=center+new Vector3(5,1.8f,2.5f);camera.transform.LookAt(center);
                        camera.Render();RenderTexture.active=texture;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();
                        sheet.SetPixels(column*width,(2-row)*height,width,height,frame.GetPixels());
                        // A perspective view at gameplay distance checks that effects survive
                        // the much smaller on-screen hero, rather than only looking good close up.
                        camera.orthographic=false;camera.fieldOfView=65;
                        camera.transform.position=center+new Vector3(2.3f,3,-5.2f);camera.transform.LookAt(center);
                        camera.Render();RenderTexture.active=texture;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();
                        if(column==1 || column==3) sheet.SetPixels((row*2+column/2)*width,0,width,height,frame.GetPixels());
                        camera.orthographic=true;
                    }
                }
                sheet.Apply();Directory.CreateDirectory("Docs/Previews");File.WriteAllBytes("Docs/Previews/Locomotion.png",sheet.EncodeToPNG());
                Debug.Log("Locomotion preview: walking, dash, and perspective views at gameplay distance. Rendered actual hero and world-space effects.");

                void Advance(bool dash)
                {
                    time+=dt;Vector3 velocity=Vector3.forward*(dash ? 23 : 7);root.transform.position+=velocity*dt;
                    hero.PreviewSpeed=velocity.magnitude;hero.PreviewAirborne=dash;
                    hero.Tick(time,dt);ik.Tick(dt,velocity,!dash);
                    effects.Motion(hero.transform.position,Vector3.forward,dash,true);ps.Simulate(dt,true,false);
                }
            }
            finally
            {
                RenderTexture.active=previous;camera.targetTexture=null;texture.Release();
                Object.DestroyImmediate(texture);Object.DestroyImmediate(sheet);Object.DestroyImmediate(frame);
                Object.DestroyImmediate(root);Object.DestroyImmediate(floor);Object.DestroyImmediate(groundMaterial);
                Object.DestroyImmediate(light.gameObject);Object.DestroyImmediate(camera.gameObject);
                if(!Application.isBatchMode && !string.IsNullOrEmpty(previousScene)) EditorSceneManager.OpenScene(previousScene);
            }
        }
        public static void VerifyRenderAndBuild()
        {
            MovementVerification.Run();Render();PrototypeSetup.BuildWindows();
        }
    }
}
