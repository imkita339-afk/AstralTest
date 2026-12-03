using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Liquid pools: each biome asset sets how deep its pools are, how far below the shore the surface sits,
    // how many pools an ordinary room gets and their colour. A pool is carved into the relief itself (HeightAt),
    // so the rendered ground, its collider, navigation and every placement agree; the liquid is a flat surface
    // at the pool's level, hidden under the shore wherever the ground stays above it. Shallow enough to wade.
    public sealed partial class SectorWorld
    {
        struct Pool
        {
            public Vector3 Center;
            public float Radius,Surface,Floor;
            public int Room;
        }
        readonly List<Pool> pools=new List<Pool>();

        void PlacePools(int seed)
        {
            pools.Clear();
            if(Layout==null) return;
            var placed=new List<Pool>();
            for(int room=1;room<Layout.Rooms.Count;room++)
            {
                var kind=Layout.Rooms[room].Kind;
                if(room==Layout.End || kind==RoomKind.Start || kind==RoomKind.Merchant || FloorLayout.IsActivity(kind) && kind!=RoomKind.Elite) continue;
                var owner=RoomBiomeAsset(room);
                if(!owner || owner.LiquidDepth<=.01f || owner.LiquidPools<=0) continue;
                var rng=new System.Random(TowerRoute.Seed(seed,room,0,57));
                int made=0;
                for(int attempt=0;attempt<14 && made<owner.LiquidPools;attempt++)
                {
                    float angle=(float)rng.NextDouble()*Mathf.PI*2;
                    float radius=(3.2f+(float)rng.NextDouble()*1.6f)*(kind==RoomKind.Treasure ? .85f : 1);
                    float distance=siteRadii[room]*(.36f+(float)rng.NextDouble()*.2f);
                    Vector3 center=sitePositions[room]+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*distance;
                    // Off the walking lines between doors and the room's middle, inside the room, apart from each other.
                    if(NearRoute(center,radius+4) || !OnLandscape(center,radius+2.5f)) continue;
                    bool crowded=false;
                    foreach(var other in placed) if(new Vector2(center.x-other.Center.x,center.z-other.Center.z).magnitude<radius+other.Radius+3) crowded=true;
                    if(crowded) continue;
                    // The surface sits just under the lowest point of the shore, so it never floats above the ground.
                    float shore=float.MaxValue;
                    for(int k=0;k<16;k++)
                    {
                        float a=k*Mathf.PI/8;
                        shore=Mathf.Min(shore,BaseHeightAt(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius));
                    }
                    float surface=shore-owner.LiquidLevel;
                    var pool=new Pool{Center=new Vector3(center.x,surface,center.z),Radius=radius,Surface=surface,Floor=surface-owner.LiquidDepth,Room=room};
                    placed.Add(pool);made++;
                }
            }
            pools.AddRange(placed);
        }

        float ApplyPools(Vector3 point,float height)
        {
            for(int i=0;i<pools.Count;i++)
            {
                var pool=pools[i];
                float dx=point.x-pool.Center.x,dz=point.z-pool.Center.z,d2=dx*dx+dz*dz;
                if(d2>=pool.Radius*pool.Radius) continue;
                float u=1-Mathf.Sqrt(d2)/pool.Radius;
                float w=Mathf.SmoothStep(0,1,u/.5f);
                height=Mathf.Lerp(height,Mathf.Min(height,pool.Floor),w);
            }
            return height;
        }

        // Decoration keeps off the water.
        bool InPool(Vector3 point,float margin=.6f)
        {
            foreach(var pool in pools)
                if(new Vector2(point.x-pool.Center.x,point.z-pool.Center.z).magnitude<pool.Radius+margin) return true;
            return false;
        }

        // How deep a point stands in liquid (0 on dry ground), for wading effects.
        public float LiquidDepthAt(Vector3 point)
        {
            float depth=0;
            foreach(var pool in pools)
            {
                if(new Vector2(point.x-pool.Center.x,point.z-pool.Center.z).magnitude>=pool.Radius) continue;
                depth=Mathf.Max(depth,pool.Surface-point.y);
            }
            return depth;
        }

        static Shader liquidShader;
        static readonly int LiquidProbeId=Shader.PropertyToID("_AstralLiquidProbe");
        static readonly int LiquidDepthId=Shader.PropertyToID("_AstralLiquidDepth");
        readonly List<Material> liquidMaterials=new List<Material>();
        Vector3 liquidProbeLast;float liquidProbeQuiet=10;
        // Rings on the liquid where the local hero wades; reduced effects calm the surface.
        void TickLiquidProbe()
        {
            float motion=AstralSession.Instance && AstralSession.Instance.ReducedEffects ? 0 : 1;
            foreach(var material in liquidMaterials) if(material) material.SetFloat("_Motion",motion);
            var hero=AstralPlayer.Local;
            liquidProbeQuiet+=Time.deltaTime;
            if(hero && pools.Count>0)
            {
                Vector3 at=hero.transform.position;
                bool wading=LiquidDepthAt(at+Vector3.up*.05f)>.01f;
                if(wading && (at-liquidProbeLast).sqrMagnitude>.0004f) liquidProbeQuiet=0;
                liquidProbeLast=at;
            }
            // The shoreline is read from the camera's depth texture.
            var eye=Camera.main;
            if(eye && pools.Count>0) eye.depthTextureMode|=DepthTextureMode.Depth;
            Shader.SetGlobalFloat(LiquidDepthId,eye && (eye.depthTextureMode&DepthTextureMode.Depth)!=0 ? 1 : 0);
            Shader.SetGlobalVector(LiquidProbeId,new Vector4(liquidProbeLast.x,liquidProbeLast.y,liquidProbeLast.z,Mathf.Min(liquidProbeQuiet,10)));
        }
        void BuildLiquids()
        {
            liquidMaterials.Clear();
            if(pools.Count==0) return;
            if(!liquidShader) liquidShader=Resources.Load<Shader>("BiomeLiquid");
            var root=new GameObject("Biome liquids").transform;root.SetParent(generated,false);
            var byBiome=new Dictionary<BiomeAsset,Material>();
            foreach(var pool in pools)
            {
                var owner=RoomBiomeAsset(pool.Room);
                if(!byBiome.TryGetValue(owner,out var material))
                {
                    material=liquidShader ? new Material(liquidShader) : CosmicVisuals.Material(owner.LiquidColor,true);
                    material.name="Liquid / "+owner.Id;
                    if(liquidShader)
                    {
                        material.SetColor("_Color",owner.LiquidColor);
                        material.SetColor("_Glow",owner.LiquidGlow);
                        material.SetFloat("_Style",(float)owner.Id);
                    }
                    TrackWorldMaterial(material);byBiome[owner]=material;liquidMaterials.Add(material);
                }
                var mesh=PoolMesh(pool);combinedMeshes.Add(mesh);
                var go=new GameObject("Liquid pool / room "+pool.Room){layer=2};go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
        }

        static Mesh PoolMesh(Pool pool)
        {
            const int rings=6,arcs=40;
            var vertices=new List<Vector3>();var uvs=new List<Vector2>();var normals=new List<Vector3>();var triangles=new List<int>();
            vertices.Add(new Vector3(pool.Center.x,pool.Surface,pool.Center.z));uvs.Add(new Vector2(0,0));normals.Add(Vector3.up);
            for(int r=1;r<=rings;r++)
            {
                float radius=pool.Radius*r/rings;
                for(int a=0;a<arcs;a++)
                {
                    float angle=a*Mathf.PI*2/arcs;
                    vertices.Add(new Vector3(pool.Center.x+Mathf.Cos(angle)*radius,pool.Surface,pool.Center.z+Mathf.Sin(angle)*radius));
                    uvs.Add(new Vector2(r/(float)rings,a/(float)arcs));normals.Add(Vector3.up);
                }
            }
            for(int a=0;a<arcs;a++) { triangles.Add(0);triangles.Add(1+(a+1)%arcs);triangles.Add(1+a); }
            for(int r=1;r<rings;r++)
            {
                int inner=1+(r-1)*arcs,outer=1+r*arcs;
                for(int a=0;a<arcs;a++)
                {
                    int b=(a+1)%arcs;
                    triangles.Add(inner+a);triangles.Add(inner+b);triangles.Add(outer+a);
                    triangles.Add(inner+b);triangles.Add(outer+b);triangles.Add(outer+a);
                }
            }
            var mesh=new Mesh{name="Liquid pool"};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetNormals(normals);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
            return mesh;
        }
    }
}
