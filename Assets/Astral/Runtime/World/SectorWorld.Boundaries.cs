using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        Material boundaryLive,sealLive,sealTransitionLive;
        readonly List<Vector4> boundaryHaze=new List<Vector4>();readonly List<Color> boundaryRim=new List<Color>();
        int ZoneOf(Vector3 point) { ZoneWeights(point,out int first,out _,out _);return first; }
        static readonly float[] boundaryHeights={0,.65f,1.5f,3,6,12,24,48,80};
        readonly List<(int site,int neighbor,GameObject root,Vector3 center,CosmicSealAnimator animation)> combatSeals=new List<(int,int,GameObject,Vector3,CosmicSealAnimator)>();
        public bool IsExitSealed(int site,int neighbor) => combatSeals.Any(g=>g.site==site && g.neighbor==neighbor && g.animation && g.animation.LogicallyClosed);
        public IEnumerable<CosmicSealAnimator> SealAnimations => combatSeals.Select(g=>g.animation);
        public Vector3 ExitSealPosition(int site,int neighbor) => combatSeals.First(g=>g.site==site && g.neighbor==neighbor).center;
        public void SyncCombatSeals()
        {
            var run=RunDirector.Instance;bool playing=run && run.IsSpawned && !RunDirector.Ended(run.Phase.Value);
            foreach(var gate in combatSeals)
            {
                bool closed=playing && (run.ActiveEncounters.Value&(1<<gate.site))!=0;
                if(gate.animation && gate.animation.SetClosed(closed)) navigation.Clear();
            }
        }
        GameObject BoundaryRibbon(string label,Transform parent,List<Vector3> vertices,List<Vector2> uv,List<int> indices,List<Vector3> solid,List<int> collision,Material material,bool shaded=false)
        {
            var mesh=new Mesh{name=label,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(mesh);mesh.SetVertices(vertices);mesh.SetUVs(0,uv);if(shaded) { mesh.SetColors(boundaryRim);mesh.SetUVs(1,boundaryHaze); }
            mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
            var go=new GameObject(label);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            var physics=new Mesh{name=label+" collision",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(physics);physics.SetVertices(solid);physics.SetTriangles(collision,0);physics.RecalculateBounds();
            go.AddComponent<MeshCollider>().sharedMesh=physics;return go;
        }
        // Light of the wall and haze above it at a point. Averaged over a wide ring: two biomes melt into each other
        // along some twenty metres of wall instead of meeting in a vertical line.
        void BoundaryShade(Vector3 point,out Color rim,out Color haze)
        {
            if(!MixedBiomes) { rim=BoundaryLight(primaryBiome ? primaryBiome : biome);haze=biome.Fog*.65f;return; }
            rim=haze=Color.clear;float total=0;
            for(int k=0;k<13;k++)
            {
                float r=k==0 ? 0 : k<7 ? 5 : 11,a=k*Mathf.PI/3+(k<7 ? 0 : .52f),weight=k==0 ? 1.5f : k<7 ? 1 : .6f;
                ZoneWeights(point+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r,out int first,out int second,out float share);
                rim+=Color.Lerp(BoundaryLight(zoneBiomes[first]),BoundaryLight(zoneBiomes[second]),share)*weight;
                haze+=Color.Lerp(zoneBiomes[first].Fog,zoneBiomes[second].Fog,share)*(.65f*weight);total+=weight;
            }
            rim/=total;haze/=total;
        }
        Color BoundaryLight(BiomeAsset owner) => owner.BoundaryMaterial ? owner.BoundaryMaterial.GetColor("_Rim") : owner.Accent;

        void BuildBoundaryWalls()
        {
            combatSeals.Clear();
            if(!biome.BoundaryMaterial) return;
            boundaryLive=new Material(biome.BoundaryMaterial);boundaryLive.renderQueue=2000;
            sealLive=new Material(boundaryLive);sealLive.SetFloat("_Seal",1);sealLive.SetColor("_Rim",new Color(.55f,.33f,.88f));
            sealTransitionLive=new Material(Resources.Load<Shader>("WorldPolish/SealTransition"));
            sealTransitionLive.SetColor("_Rim",new Color(.55f,.33f,.88f));sealTransitionLive.SetColor("_FogTint",biome.Fog*.65f);
            sealTransitionLive.SetFloat("_HalfWidth",14*RoomWidthScale);
            TrackWorldMaterial(boundaryLive);TrackWorldMaterial(sealLive);TrackWorldMaterial(sealTransitionLive);
            sealLive.SetColor("_FogTint",biome.Fog*.65f);
            int zones=MixedBiomes ? zoneBiomes.Length : 1;
            for(int zone=0;zone<zones;zone++)
            {
                // One material for every zone: the biome light is in the vertices. Each zone keeps its own mist.
                var owner=MixedBiomes ? zoneBiomes[zone] : biome;
                boundaryRim.Clear();boundaryHaze.Clear();
                var vertices=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();var solid=new List<Vector3>();var collision=new List<int>();
                var mist=new List<Vector3>();float distance=0;
                // Exactly the clipped terrain's exterior, including both sides of every winding passage.
                // Shared faces have no segment end caps or overlapping solid boxes to catch a capsule.
                foreach(var edge in landscapeEdges)
                {
                    if(MixedBiomes && ZoneOf((edge.a+edge.b)*.5f)!=zone) continue;
                    Vector3 p=edge.a-Vector3.up*.65f,q=edge.b-Vector3.up*.65f;float length=Vector3.Distance(p,q);
                    AddVisualBoundary(vertices,uv,indices,p,q,distance,distance+length);
                    BoundaryShade(p,out var rimP,out var hazeP);BoundaryShade(q,out var rimQ,out var hazeQ);
                    for(int row=0;row<boundaryHeights.Length;row++)
                    { boundaryRim.Add(rimP);boundaryRim.Add(rimQ);boundaryHaze.Add(hazeP);boundaryHaze.Add(hazeQ); }
                    AddCollisionFace(solid,collision,p,q);distance+=length;
                    if(distance>=2) { mist.Add((edge.a+edge.b)*.5f);distance=0; }
                }
                if(vertices.Count>0)
                {
                    var wall=BoundaryRibbon("Shader boundary / "+owner.Id,generated,vertices,uv,indices,solid,collision,boundaryLive,true);
                    BiomeAtmosphere.Create(wall.transform,mist.ToArray(),owner.Id,true);
                }
            }
            for(int site=0;site<sitePositions.Length;site++)
            {
                foreach(int neighbor in Layout.Rooms[site].Neighbors) BuildCombatSeal(site,neighbor);
            }
            SyncCombatSeals();
        }
        static void AddCollisionFace(List<Vector3> vertices,List<int> indices,Vector3 p,Vector3 q)
        {
            int n=vertices.Count;vertices.AddRange(new[]{p,q,q+Vector3.up*80,p+Vector3.up*80});
            indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3,n+2,n+1,n,n+3,n+2,n});
        }
        static void AddVisualBoundary(List<Vector3> vertices,List<Vector2> uv,List<int> indices,Vector3 p,Vector3 q,float u,float v)
        {
            // Shared world-space displacement in the shader keeps adjoining strips seamless.
            // Extra height rows let the surface breathe without changing the collision mesh.
            int start=vertices.Count;
            foreach(float h in boundaryHeights)
            {
                vertices.Add(p+Vector3.up*h);vertices.Add(q+Vector3.up*h);
                uv.Add(new Vector2(u,h));uv.Add(new Vector2(v,h));
            }
            for(int row=0;row<boundaryHeights.Length-1;row++)
            {
                int n=start+row*2;indices.AddRange(new[]{n,n+1,n+3,n,n+3,n+2});
            }
        }
        void BuildCombatSeal(int site,int neighbor)
        {
            Vector3[] path=paths[site<neighbor ? (site,neighbor) : (neighbor,site)];if(site>neighbor) path=path.Reverse().ToArray();
            float radius=siteRadii[site]-2.5f*RoomWidthScale;int at=1;
            while(at<path.Length-1 && new Vector2(path[at].x-Position(site).x,path[at].z-Position(site).z).magnitude<radius) at++;
            float previous=new Vector2(path[at-1].x-Position(site).x,path[at-1].z-Position(site).z).magnitude;
            float next=new Vector2(path[at].x-Position(site).x,path[at].z-Position(site).z).magnitude;
            Vector3 center=SurfacePoint(Vector3.Lerp(path[at-1],path[at],Mathf.InverseLerp(previous,next,radius)));Vector3 direction=path[at]-path[at-1];direction.y=0;direction.Normalize();
            Vector3 side=Vector3.Cross(Vector3.up,direction);
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();var solid=new List<Vector3>();var collision=new List<int>();
            var mist=new List<Vector3>();
            const int segments=24;
            float halfWidth=14*RoomWidthScale;
            for(int i=0;i<segments;i++)
            {
                float a=-halfWidth+2*halfWidth*i/segments,b=-halfWidth+2*halfWidth*(i+1)/segments;
                Vector3 p=SurfacePoint(center+side*a,-1),q=SurfacePoint(center+side*b,-1);
                AddVisualBoundary(vertices,uv,indices,p,q,a,b);AddCollisionFace(solid,collision,p,q);mist.Add((p+q)*.5f+Vector3.up);
            }
            var gate=BoundaryRibbon("Combat seal / "+site+" to "+neighbor,generated,vertices,uv,indices,solid,collision,sealLive);
            var moving=new GameObject("Seal transition visual");moving.transform.SetParent(gate.transform,false);
            moving.AddComponent<MeshFilter>().sharedMesh=gate.GetComponent<MeshFilter>().sharedMesh;
            var transition=moving.AddComponent<MeshRenderer>();transition.sharedMaterial=sealTransitionLive;
            transition.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;transition.receiveShadows=false;
            var mistRoot=BiomeAtmosphere.Create(gate.transform,mist.ToArray(),RoomBiome(site),true).gameObject;
            var animation=gate.AddComponent<CosmicSealAnimator>();
            animation.Initialize(gate.GetComponent<Collider>(),gate.GetComponent<Renderer>(),transition,mistRoot);
            combatSeals.Add((site,neighbor,gate,center,animation));
        }
    }
}
