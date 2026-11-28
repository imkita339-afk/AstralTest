using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    // Prepared for the integrator's one Unity process. Never runs automatically.
    public static class WorldPolishVerification
    {
        static void Check(bool value,string message) { if(!value)throw new InvalidDataException("WORLD POLISH: "+message); }
        [MenuItem("Astral/Polish/World/Validate assets and bounded presentation geometry")]
        public static void ValidateAssets()
        {
            WorldPolishAssets.ValidatePersistence();
            foreach(string name in new[]{"Foliage","Moth","SealTransition"})
            {
                var shader=Resources.Load<Shader>("WorldPolish/"+name);
                Check(shader && !ShaderUtil.ShaderHasError(shader),"Missing/errored shader "+name);
            }
            var terrainShader=Shader.Find("Astral/Layered Biome Terrain");
            Check(terrainShader && !ShaderUtil.ShaderHasError(terrainShader),"Actual terrain receiver shader has an import error");
            var library=AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>("Assets/Astral/Content/Environment.asset");
            Check(library && library.Find("CrystalCluster").Model==AssetDatabase.LoadAssetAtPath<GameObject>(WorldPolishAssets.CrystalPrefab),"Polished crystal variant is not bound");
            var host=new GameObject("World moth geometry validation");
            try
            {
                var habitat=host.AddComponent<WorldCrystalHabitat>();
                for(int i=0;i<80;i++)habitat.Register(new Vector3(i*.01f,1.5f,1),.65f,i*37);
                habitat.TickForReview(0,Vector3.zero,false);
                Check(habitat.AnchorCount==64 && habitat.ActiveMoths==32,"Moth budgets are not bounded");
                var mesh=host.GetComponent<MeshFilter>().sharedMesh;
                Check(mesh.vertexCount==32*96 && mesh.triangles.Length==32*96,"Moths lost wing/body solid geometry");
                var p=mesh.vertices;var n=mesh.normals;var indices=mesh.triangles;
                for(int i=0;i<indices.Length;i+=3)
                {
                    int a=indices[i],b=indices[i+1],c=indices[i+2];
                    Check(Vector3.Dot(Vector3.Cross(p[b]-p[a],p[c]-p[a]),n[a])>0,"Moth face orientation disagrees with actual Unity Cube");
                }
                habitat.TickForReview(.025f,Vector3.zero,false);
                Check(mesh.vertices.Where((v,i)=>(v-p[i]).sqrMagnitude>.0000001f).Any(),"Moth flight/flap did not change geometry");
                habitat.TickForReview(0,new Vector3(200,0,200),false);
                Check(habitat.ActiveMoths==0 && !host.GetComponent<Renderer>().enabled,"Far moths are still rendered");
                Check(host.GetComponentsInChildren<Collider>().Length==0,"Decorative moth acquired physics");
            }
            finally { Object.DestroyImmediate(host); }
            var gate=new GameObject("World seal lifecycle validation");
            try
            {
                var collision=gate.AddComponent<BoxCollider>();var backing=gate.AddComponent<MeshRenderer>();
                var visual=new GameObject("Transition");visual.transform.SetParent(gate.transform);var moving=visual.AddComponent<MeshRenderer>();
                var animation=gate.AddComponent<CosmicSealAnimator>();animation.Initialize(collision,backing,moving,null);
                animation.SetClosed(true,false);Check(collision.enabled && animation.LogicallyClosed,"Close did not block immediately");
                animation.StepForReview(.09f,false);float v=animation.Visibility;
                Check(v>0 && v<1,"Seal closing lacks intermediate visual phase");
                animation.SetClosed(false,false);Check(!collision.enabled && !animation.LogicallyClosed && animation.Visibility==v,"Open incorrectly tied physics to fading visual");
                animation.StepForReview(1,false);Check(animation.Visibility==0 && !moving.enabled && gate.activeSelf,"Visual lifetime left a closed logical root");
            }
            finally { Object.DestroyImmediate(gate); }
            Debug.Log("WORLD POLISH PASS: persistent authored materials, shaders, bounded wing/body geometry, movement and distance culling.");
        }
        [Serializable] sealed class Review
        {
            public string kind="actual generated Unity world audit";
            public int biome,runSeed,localFloor,topologySeed,dressingSeed,generationToken,placedProps,vegetationPatches,tufts,seals,mothAnchors,moths;
            public FamilyCount[] families;
            public string status="PASS";
        }
        [Serializable] sealed class FamilyCount { public string id;public int count; }
        // Call after each actual Generate for all three biomes/multiple seeds and
        // between encounter state changes. No substitute synthetic map is created.
        public static void VerifyGeneratedWorld(SectorWorld world,string outputPath)
        {
            Check(world,"Missing generated world");
            var root=world.WorldGenerationRoot;Check(root && root.gameObject.activeInHierarchy,"Missing active current generation root");
            var state=world.WorldFloorState;
            var review=new Review{biome=(int)world.CurrentBiome,runSeed=state.RunSeed,localFloor=state.LocalFloor,topologySeed=state.TopologySeed,
                dressingSeed=state.DressingSeed,generationToken=world.WorldGenerationToken};
            var families=new Dictionary<string,int>();
            // Include culled modules from this floor, and separately reject active
            // stale roots. An inactive old root awaiting Destroy is not leakage.
            foreach(var stamp in world.GetComponentsInChildren<WorldBiomePropStamp>())
                Check(stamp.transform.IsChildOf(root),"An old generation remained active");
            foreach(var stamp in root.GetComponentsInChildren<WorldBiomePropStamp>(true))
            {
                Check(stamp.Biome==world.CurrentBiome && stamp.GenerationToken==world.WorldGenerationToken,"Stale generation/biome instance remained active");
                Check(WorldDecorationPolicy.IsAllowed(world.CurrentBiome,stamp.Family),"Foreign placed family "+stamp.Family);
                families.TryGetValue(stamp.Family,out int count);families[stamp.Family]=count+1;
                var collider=stamp.GetComponent<BoxCollider>();
                if(collider)
                {
                    var entry=AstralSession.Instance.Catalog.Environment.Find(stamp.Family);
                    Check(entry!=null && (collider.size-entry.ColliderSize).sqrMagnitude<.000001f,"Placed prop ColliderSize changed: "+stamp.Family);
                }
                review.placedProps++;
            }
            review.families=families.OrderBy(p=>p.Key).Select(p=>new FamilyCount{id=p.Key,count=p.Value}).ToArray();
            Check(review.placedProps>0,"No placed instance stamps found");
            var terrain=root.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r.name=="Open biome terrain");
            Check(terrain && terrain.sharedMaterial.shader.name=="Astral/Layered Biome Terrain","Actual Moon receiver is not the terrain shader");
            Check(Mathf.Abs(terrain.sharedMaterial.GetFloat("_BiomeStyle")-(float)world.CurrentBiome)<.1f,"Wrong biome surface style");
            var surface=terrain.GetComponent<Collider>();Check(surface,"Missing actual terrain collider");
            foreach(var patch in root.GetComponentsInChildren<WorldVegetationPatch>(true))
            {
                Check(patch.Biome==world.CurrentBiome && patch.TuftCount<=WorldDecorationPolicy.TuftBudget(world.CurrentBiome),"Wrong/excess foliage variant");
                Check(patch.GetComponentsInChildren<Collider>(true).Length==0,"Foliage changed collision/nav");
                foreach(var anchor in patch.Anchors)
                {
                    Vector3 p=patch.transform.TransformPoint(anchor);
                    Check(surface.Raycast(new Ray(p+Vector3.up*2,Vector3.down),out var hit,4) && Mathf.Abs(p.y-hit.point.y)<.06f,"Foliage root is not planted on the actual terrain mesh");
                }
                review.vegetationPatches++;review.tufts+=patch.TuftCount;
            }
            Check(review.vegetationPatches>0,"Missing biome vegetation");
            foreach(var habitat in root.GetComponentsInChildren<WorldCrystalHabitat>(true))
            {
                Check(world.CurrentBiome==BiomeId.StarCemetery,"Cemetery habitat leaked into another biome");
                Check(habitat.AnchorCount<=64 && habitat.ActiveMoths<=32,"Moth budgets exceeded");
                review.mothAnchors+=habitat.AnchorCount;review.moths+=habitat.ActiveMoths;
            }
            Check(world.CurrentBiome!=BiomeId.StarCemetery || review.mothAnchors>0,"Cemetery crystals have no moth habitat anchors");
            int crystalMaterials=0;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach(var material in renderer.sharedMaterials)
                if(material && (material.name.StartsWith("env_v2_Crystal_Polished",StringComparison.Ordinal) ||
                   material.name.StartsWith("env_v2_CrystalLight_Polished",StringComparison.Ordinal)))
                {
                    Check(material.IsKeywordEnabled("_EMISSION") && material.GetTexture("_EmissionMap") &&
                        (material.globalIlluminationFlags&MaterialGlobalIlluminationFlags.EmissiveIsBlack)==0,"Placed crystal clone lost authored emission");
                    crystalMaterials++;
                }
            Check(world.CurrentBiome!=BiomeId.StarCemetery || crystalMaterials>0,"Actual placed crystals have no polished material");
            foreach(var seal in world.SealAnimations)
            {
                Check(seal.CollisionEnabled==seal.LogicallyClosed,"Animated visual changed collision truth");
                Check(seal.Visibility>=0 && seal.Visibility<=1,"Seal visual escaped bounds");review.seals++;
            }
            if(!string.IsNullOrEmpty(outputPath))
            { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));File.WriteAllText(outputPath,JsonUtility.ToJson(review,true)); }
            Debug.Log("WORLD POLISH GENERATED PASS: biome "+world.CurrentBiome+", props "+review.placedProps+", tufts "+review.tufts+", seals "+review.seals);
        }
    }
}
