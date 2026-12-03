using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Renders every budgeted creature and weapon model (shaded + wireframe) to PNGs, for before/after
    // checks of MeshBudget. Batch: -executeMethod Astral.Editor.MeshBudgetPreview.Render -astralPreviewDir <dir>
    public static class MeshBudgetPreview
    {
        const string R="Assets/Astral/";
        static readonly (string model,string material)[] Targets=
        {
            (R+"Resources/DrillWorm/DrillWorm.fbx",R+"Resources/DrillWorm/DrillWorm.mat"),
            (R+"Resources/MyceliumWyrm/MyceliumWyrm.fbx",R+"Resources/MyceliumWyrm/MyceliumWyrm.mat"),
            (R+"Resources/InfectedBeetle/InfectedBeetle.fbx",R+"Resources/InfectedBeetle/InfectedBeetle.mat"),
            (R+"Resources/MushroomEye/MushroomEye.fbx",R+"Resources/MushroomEye/MushroomEye.mat"),
            (R+"Resources/CoilRobot/CoilRobot.fbx",R+"Resources/CoilRobot/CoilRobot.mat"),
            (R+"Resources/Firearms/Firearms.fbx",R+"Resources/Firearms/Firearms.mat"),
            (R+"Resources/Bows/Bows.fbx",R+"Resources/Bows/BowsA.mat"),
            (R+"Resources/CemeteryEnemies/energy-cube.prefab",null),
            (R+"Art/Enemies/Cemetery/v2/Archive/flying-star.prefab",null),
            (R+"Resources/CemeteryEnemies/star-slime.prefab",null),
            (R+"Art/Weapons/Imprint/Imprint.fbx",R+"Art/Weapons/Imprint/ImprintFinish.mat"),
            (R+"Art/Weapons/Imprint/Masquerade.fbx",R+"Art/Weapons/Imprint/ImprintFinish.mat"),
            (R+"Art/Weapons/OneHanded/Katana.fbx",R+"Art/Weapons/OneHanded/OneHandedFinishes.mat"),
            (R+"Art/Weapons/GravihammerProgression/01-Gravihammer.prefab",null),
            (R+"Art/Weapons/GravihammerProgression/04-Axe.prefab",null),
            (R+"Prefabs/Gravihammer.prefab",null),
            (R+"Prefabs/GravihammerAxe.prefab",null),
        };

        public static void ApplyAndRender()
        {
            MeshBudget.Apply();
            Render();
            // AuthoredWormRig cuts its death chunks from mesh.triangles: that must stay the base level only.
            var worm=AssetDatabase.LoadAllAssetsAtPath(R+"Resources/DrillWorm/DrillWorm.fbx").OfType<Mesh>().First();
            Debug.Log($"MESHLODCHECK worm triangles[]: {worm.triangles.Length/3}, base level {MeshBudget.Triangles(worm)}, LODs {worm.lodCount}");
        }

        // Builds the runtime rigs from the budgeted meshes, poses a worm, breaks it into death chunks
        // and renders the result, so a broken skin or weight set shows up before a build.
        public static void CheckRigs()
        {
            var dir=Arg("-astralPreviewDir") ?? "Temp/MeshBudgetPreview";
            Directory.CreateDirectory(dir);
            foreach(var kind in new[]{AuthoredWormRig.DrillWorm,AuthoredWormRig.MyceliumWyrm})
            {
                var model=new GameObject(kind.Id+" rig check").transform;
                var rig=AuthoredWormRig.Create(model,kind);
                if(rig==null) { Debug.LogError("RIGCHECK "+kind.Id+": rig failed");continue; }
                for(int i=0;i<rig.Segments.Length;i++)
                {
                    var s=rig.Segments[i];
                    s.localPosition+=new Vector3(Mathf.Sin(i*.7f)*.35f,0,0);
                    s.localRotation=Quaternion.Euler(0,Mathf.Cos(i*.7f)*25,0);
                }
                var skin=model.GetComponent<SkinnedMeshRenderer>();
                skin.updateWhenOffscreen=true;
                File.WriteAllBytes(Path.Combine(dir,kind.Id+"-rig.png"),RenderModel(model.gameObject,null));
                rig.BreakIntoChunks();
                int chunks=model.GetComponentsInChildren<MeshFilter>().Count(f=>f.sharedMesh && f.sharedMesh.vertexCount>0);
                Debug.Log($"RIGCHECK {kind.Id}: skin {MeshBudget.Triangles(skin.sharedMesh)} tris, {skin.sharedMesh.lodCount} LODs, {chunks} death chunks");
                File.WriteAllBytes(Path.Combine(dir,kind.Id+"-chunks.png"),RenderModel(model.gameObject,null));
                UnityEngine.Object.DestroyImmediate(model.gameObject);
            }
            var beetle=new GameObject("Beetle rig check").transform;
            Debug.Log("RIGCHECK InfectedBeetle: "+(AuthoredBeetleRig.Create(beetle)!=null ? "ok" : "failed"));
            UnityEngine.Object.DestroyImmediate(beetle.gameObject);
            foreach(var kind in new[]{EnemyArchetype.MushroomEye,EnemyArchetype.CoilRobot})
            {
                var model=new GameObject(kind+" rig check").transform;
                Debug.Log($"RIGCHECK {kind}: "+(AuthoredCreatureRig.Create(model,kind)!=null ? "ok" : "failed"));
                UnityEngine.Object.DestroyImmediate(model.gameObject);
            }
        }

        public static void Render()
        {
            MeshBudget.Report();
            var dir=Arg("-astralPreviewDir") ?? "Temp/MeshBudgetPreview";
            Directory.CreateDirectory(dir);
            foreach(var (model,material) in Targets)
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(model);
                if(!asset) { Debug.LogWarning("MeshBudgetPreview: missing "+model);continue; }
                var png=RenderModel(asset,material!=null ? AssetDatabase.LoadAssetAtPath<Material>(material) : null);
                File.WriteAllBytes(Path.Combine(dir,Path.GetFileNameWithoutExtension(model)+".png"),png);
            }
            CheckLodSelection();
            Debug.Log("MeshBudgetPreview: rendered to "+dir);
        }

        static string Arg(string name) => Environment.GetCommandLineArgs().SkipWhile(a=>a!=name).Skip(1).FirstOrDefault();

        static (GameObject root,Camera camera,Light light) Stage(GameObject asset,Material material)
        {
            var root=(GameObject)UnityEngine.Object.Instantiate(asset);
            root.transform.position=Vector3.zero;
            foreach(var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if(material) r.sharedMaterials=Enumerable.Repeat(material,Mathf.Max(1,r.sharedMaterials.Length)).ToArray();
                if(r is SkinnedMeshRenderer s) s.updateWhenOffscreen=true;
            }
            var camera=new GameObject("Preview camera").AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.17f,.2f);
            camera.fieldOfView=30;camera.nearClipPlane=.01f;camera.farClipPlane=2000;
            var light=new GameObject("Preview light").AddComponent<Light>();
            light.type=LightType.Directional;light.intensity=1.25f;light.transform.rotation=Quaternion.Euler(40,-35,0);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.45f,.45f,.5f);
            return (root,camera,light);
        }

        static Bounds BoundsOf(GameObject root)
        {
            var renderers=root.GetComponentsInChildren<Renderer>(true).Where(r=>r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            var b=renderers.Length>0 ? renderers[0].bounds : new Bounds(Vector3.zero,Vector3.one);
            foreach(var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        static void Aim(Camera camera,Bounds b,float distanceScale)
        {
            float radius=Mathf.Max(.01f,b.extents.magnitude);
            float distance=radius/Mathf.Sin(camera.fieldOfView*.5f*Mathf.Deg2Rad)*distanceScale;
            var direction=Quaternion.Euler(22,-38,0)*Vector3.back;
            camera.transform.position=b.center-direction*-distance;
            camera.transform.LookAt(b.center);
        }

        static Texture2D Shoot(Camera camera,int size,bool wire)
        {
            var rt=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGB32);
            rt.antiAliasing=4;
            camera.targetTexture=rt;
            bool previous=GL.wireframe;
            GL.wireframe=wire;
            camera.Render();
            GL.wireframe=previous;
            var active=RenderTexture.active;RenderTexture.active=rt;
            var tex=new Texture2D(size,size,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,size,size),0,0);tex.Apply();
            RenderTexture.active=active;camera.targetTexture=null;RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        static byte[] RenderModel(GameObject asset,Material material)
        {
            var (root,camera,light)=Stage(asset,material);
            try
            {
                Aim(camera,BoundsOf(root),1.05f);
                var shaded=Shoot(camera,640,false);var wire=Shoot(camera,640,true);
                var sheet=new Texture2D(1280,640,TextureFormat.RGB24,false);
                sheet.SetPixels(0,0,640,640,shaded.GetPixels());sheet.SetPixels(640,0,640,640,wire.GetPixels());sheet.Apply();
                return sheet.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(light.gameObject); }
        }

        // Confirms the renderer actually switches to coarser Mesh LODs with distance: a far shot with
        // automatic selection must differ from the same shot forced to LOD 0.
        static void CheckLodSelection()
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(R+"Resources/InfectedBeetle/InfectedBeetle.fbx");
            var material=AssetDatabase.LoadAssetAtPath<Material>(R+"Resources/InfectedBeetle/InfectedBeetle.mat");
            if(!asset) return;
            var (root,camera,light)=Stage(asset,material);
            try
            {
                var skin=root.GetComponentInChildren<SkinnedMeshRenderer>();
                Debug.Log($"MESHLODCHECK mesh LODs: {skin.sharedMesh.lodCount}, threshold {QualitySettings.meshLodThreshold}");
                foreach(float far in new[]{1.05f,4f,10f})
                {
                    Aim(camera,BoundsOf(root),far);
                    skin.forceMeshLod=-1;var auto=Shoot(camera,512,true);
                    skin.forceMeshLod=0;var full=Shoot(camera,512,true);
                    skin.forceMeshLod=-1;
                    var a=auto.GetPixels32();var f=full.GetPixels32();
                    int differ=0;for(int i=0;i<a.Length;i++) if(Mathf.Abs(a[i].g-f[i].g)>8) differ++;
                    Debug.Log($"MESHLODCHECK distance x{far}: {differ} pixels differ between auto LOD and LOD0");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(light.gameObject); }
        }
    }
}
