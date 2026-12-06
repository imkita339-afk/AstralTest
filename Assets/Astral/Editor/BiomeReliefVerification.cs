using System;
using System.Linq;
using UnityEngine;

namespace Astral.Editor
{
    internal static class BiomeReliefVerification
    {
        static void Check(bool condition,string message)
        { if(!condition) throw new Exception(message);Debug.Log("RELIEF PASS: "+message); }
        public static void Verify()
        {
            var world=SectorWorld.Instance;var biome=AstralSession.Instance.Catalog.Biome(RunDirector.Instance.Floor.Value.Biome);
            Check(biome.TerrainMaterial && biome.TerrainMaterial.shader.isSupported && biome.BoundaryMaterial && biome.BoundaryMaterial.shader.isSupported,"terrain and boundary shaders are supported: "+biome.Id);
            var terrain=world.GetComponentsInChildren<MeshCollider>().First(c=>c.sharedMesh && c.sharedMesh.name=="Continuous winding landscape");
            string[] layers = { "Base", "Rock", "Patch", "Grass", "Shrub" };
            var surfaces = terrain.GetComponentsInChildren<MeshRenderer>();
            Check(surfaces.Length == world.FloorBiomes.Count(), "a terrain surface for each biome on the floor");
            foreach (var renderer in surfaces)
            {
                var material = renderer.sharedMaterial;
                var textures = layers.Select(layer => material.GetTexture("_" + layer + "Tex")).ToArray();
                Check(material.GetFloat("_GroundCover") > 0 && textures.All(t => t && t.wrapMode == TextureWrapMode.Repeat)
                    && textures.Distinct().Count() == layers.Length, "five repeating surfaces on " + material.name);
                var normals = layers.Select(layer => material.GetTexture("_" + layer + "Normal")).ToArray();
                Check(normals.All(t => t && t.wrapMode == TextureWrapMode.Repeat) && normals.Distinct().Count() == layers.Length,
                    "distinct repeating normal maps on all five layers of " + material.name);
            }
            var plants = world.WorldGenerationRoot.GetComponentsInChildren<WorldVegetationPatch>(true);
            Check(plants.Any(p => p.ShrubCount > 0) && plants.Any(p => p.TuftCount > p.ShrubCount),
                "grass and shrubs on the generated floor: " + biome.Id);
            float low=float.MaxValue,high=float.MinValue;int samples=0;bool localRelief=false;
            foreach(var path in world.LandscapePaths) foreach(var point in path)
            {
                float y=world.HeightAt(point);low=Mathf.Min(low,y);high=Mathf.Max(high,y);samples++;
                CheckSurface(point);
            }
            void CheckSurface(Vector3 point)
            {
                var hits=Physics.RaycastAll(world.SurfacePoint(point,8),Vector3.down,16,~(1<<2));
                var hit=hits.FirstOrDefault(h=>h.collider==terrain);
                if(!hit.collider || Mathf.Abs(hit.point.y-world.HeightAt(point))>.15f) throw new Exception("Render/collider relief disagreement");
            }
            for(int i=0;i<world.Layout.Rooms.Count;i++)
            {
                Vector3 p=world.Position(i);
                if(Mathf.Abs(world.HeightAt(p+Vector3.right*10)-p.y)>.7f || Mathf.Abs(world.HeightAt(p+Vector3.forward*10)-p.y)>.7f) localRelief=true;
            }
            Check(samples>100 && high-low>2 && localRelief,"height changes exist inside areas and across connecting routes: "+biome.Id+" / "+(high-low).ToString("0.0")+"m");
            var walls=world.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name.StartsWith("Shader boundary /")).ToArray();
            Check(walls.Length>0 && walls.All(w=>w.GetComponent<MeshCollider>() && w.sharedMaterial.renderQueue<=2500),"opaque cosmic walls have physical boundaries while linking routes stay open: "+biome.Id);
        }
    }
}
