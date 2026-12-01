using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        Transform polishScope;
        WorldCrystalHabitat crystalHabitat;
        WorldPolishResourceOwner polishResources;
        readonly HashSet<string> blockedPolishFamilies=new HashSet<string>();
        public BiomeId CurrentBiome => biome ? biome.Id : BiomeId.StarCemetery;
        public RunFloorState WorldFloorState => floorState;
        public Transform WorldGenerationRoot => polishScope;
        public int WorldGenerationToken => polishScope ? polishScope.GetInstanceID() : 0;
        void RefreshPolishScope()
        {
            Transform scope=generated;
            while(scope && scope.parent && scope.parent!=transform)scope=scope.parent;
            if(scope==polishScope)return;
            // Generate already deactivates the former root before deferred destruction.
            // Never retain its anchor registry, material identity, or variant decisions.
            polishScope=scope;crystalHabitat=null;blockedPolishFamilies.Clear();
            polishResources=scope.GetComponent<WorldPolishResourceOwner>();
            if(!polishResources)polishResources=scope.gameObject.AddComponent<WorldPolishResourceOwner>();
            polishResources.Own(terrainLive);
            // The shared ground keeps the floor's primary style even while a zone is being dressed.
            if(terrainLive && terrainLive.HasProperty("_BiomeStyle"))terrainLive.SetFloat("_BiomeStyle",(float)PrimaryBiome);
        }
        void TrackWorldMaterial(Material clone) { RefreshPolishScope();polishResources.Own(clone); }
        string ResolveWorldFamily(string requested)
        {
            RefreshPolishScope();string resolved=WorldDecorationPolicy.Resolve(CurrentBiome,requested);
            if(resolved==null && blockedPolishFamilies.Add(requested))Debug.LogWarning("Blocked foreign world family "+requested+" in "+CurrentBiome);
            return resolved;
        }
        Material CrystalSource(Material source)
        {
            if(CurrentBiome!=BiomeId.StarCemetery || !source)return source;
            if(source.name=="env_v2_Crystal")return Resources.Load<Material>("WorldPolish/CemeteryCrystal") ?? source;
            if(source.name=="env_v2_CrystalLight")return Resources.Load<Material>("WorldPolish/CemeteryCrystalLight") ?? source;
            return source;
        }
        void StampWorldProp(Transform root,string requested,string resolved,Vector3 colliderSize,bool solid,float scale,float yaw)
        {
            var stamp=root.gameObject.AddComponent<WorldBiomePropStamp>();stamp.Biome=CurrentBiome;
            stamp.RequestedFamily=requested;stamp.Family=resolved;stamp.GenerationToken=WorldGenerationToken;
            Vector3 half=colliderSize*scale*.5f;
            if(!solid)half=new Vector3(Mathf.Max(.2f,half.x),half.y,Mathf.Max(.2f,half.z));
            float c=Mathf.Abs(Mathf.Cos(yaw*Mathf.Deg2Rad)),s=Mathf.Abs(Mathf.Sin(yaw*Mathf.Deg2Rad));
            stamp.ObstacleHalfSize=new Vector3(c*half.x+s*half.z,half.y,s*half.x+c*half.z);
            if(resolved!="CrystalCluster" || CurrentBiome!=BiomeId.StarCemetery)return;
            if(!crystalHabitat)
            {
                var go=new GameObject("Cemetery crystal habitat"){layer=2};go.transform.SetParent(polishScope,false);
                crystalHabitat=go.AddComponent<WorldCrystalHabitat>();
            }
            Vector3 point=polishScope.InverseTransformPoint(root.TransformPoint(new Vector3(0,1.55f,0)));
            int seed=TowerRoute.Seed(floorState.DressingSeed,Mathf.RoundToInt(root.localPosition.x*10),Mathf.RoundToInt(root.localPosition.z*10),31);
            crystalHabitat.Register(point,.65f*scale,seed);
        }
        // Preferred common BuildLandmark hook; the Resolve guard also fixes the old
        // shared path if integration has not replaced that method body yet.
        void BuildPolishedLandmark(int index)
        {
            var site=Layout.Rooms[index];Vector3 p=Position(index);
            if(index%3==1)
            {
                Vector3 offset = new Vector3(-11,0,5)*RoomWidthScale;
                for (int i=0; i<8; i++)
                {
                    Vector3 foot = p + Quaternion.Euler(0,i*45,0)*offset;
                    if (!OnLandscape(foot,1.5f) || NearRoute(foot,5.2f)) continue;
                    PlaceEnvironment("TowerPillar",SurfacePoint(foot,-1.5f),.62f,index*29);
                    break;
                }
            }
            if(site.Kind==RoomKind.Start || site.Kind==RoomKind.Treasure)
                PlaceEnvironment(site.Kind==RoomKind.Start ? WorldDecorationPolicy.StartLandmark(CurrentBiome) : WorldDecorationPolicy.TreasureLandmark(CurrentBiome),
                    SurfacePoint(p+(index==0 ? Vector3.left*6 : Vector3.zero)),.8f,index*19,false);
        }
        void DressPolishSite(int site)
        {
            RefreshPolishScope();var rng=new System.Random(TowerRoute.Seed(floorState.DressingSeed,site,0,37));
            int budget=WorldDecorationPolicy.TuftBudget(CurrentBiome);
            var points=new List<Vector3>(budget);var normals=new List<Vector3>(budget);
            var obstacles=generated.GetComponentsInChildren<WorldBiomePropStamp>();Vector3 center=Position(site);
            for(int i=0;i<budget*6 && points.Count<budget;i++)
            {
                float a=(float)rng.NextDouble()*Mathf.PI*2;
                float radius=Mathf.Sqrt((float)rng.NextDouble())*(siteRadii[site]-2);
                if(radius<5.5f)continue;
                Vector3 p=center+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius);
                if(!OnLandscape(p,1.3f) || NearRoute(p,4.1f))continue;
                Vector3 n=SurfaceNormal(p);if(n.y<.87f)continue;
                bool blocked=false;
                foreach(var obstacle in obstacles)
                {
                    Vector3 d=p-obstacle.transform.position;var half=obstacle.ObstacleHalfSize;
                    if(Mathf.Abs(d.x)<half.x+.28f && Mathf.Abs(d.z)<half.z+.28f) { blocked=true;break; }
                }
                if(blocked)continue;
                p=SurfacePoint(p);
                if(landscapeCollider && landscapeCollider.Raycast(new Ray(p+Vector3.up*12,Vector3.down),out var hit,24)) { p=hit.point;n=hit.normal; }
                if(n.y<.87f)continue;
                points.Add(generated.InverseTransformPoint(p-Vector3.up*.022f));normals.Add(n);
            }
            // Mixed rooms: every biome zone grows its own vegetation.
            var groups=new Dictionary<BiomeId,(List<Vector3> p,List<Vector3> n)>();
            for(int i=0;i<points.Count;i++)
            {
                var zone=MixedBiomes ? BiomeAt(generated.TransformPoint(points[i])) : CurrentBiome;
                if(!groups.TryGetValue(zone,out var group)) groups[zone]=group=(new List<Vector3>(),new List<Vector3>());
                group.p.Add(points[i]);group.n.Add(normals[i]);
            }
            foreach(var group in groups)
                WorldVegetationPatch.Create(generated,generated.InverseTransformPoint(center),group.Value.p.ToArray(),group.Value.n.ToArray(),group.Key,TowerRoute.Seed(floorState.DressingSeed,site,(int)group.Key,39));
        }
    }
}
