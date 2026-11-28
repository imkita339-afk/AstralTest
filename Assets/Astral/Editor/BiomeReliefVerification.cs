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
            var textures=new[]{"_BaseTex","_RockTex","_PatchTex"}.Select(biome.TerrainMaterial.GetTexture).ToArray();
            Check(textures.All(t=>t && t.wrapMode==TextureWrapMode.Repeat) && textures.Distinct().Count()==3,"three distinct seamless surface layers: "+biome.Id);
            Check(new[]{"_BaseNormal","_RockNormal","_PatchNormal"}.All(p=>biome.TerrainMaterial.GetTexture(p)),"all surface layers have normal maps: "+biome.Id);
            var terrain=world.GetComponentsInChildren<MeshCollider>().First(c=>c.sharedMesh && c.sharedMesh.name=="Continuous winding landscape");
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
