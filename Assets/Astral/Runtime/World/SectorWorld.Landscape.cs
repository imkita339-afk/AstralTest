using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        // All horizontal layout and dressing dimensions share the same scale; actors retain their size.
        const float RoomWidthScale=1.5f;
        const float RoomSpacing=32*RoomWidthScale;
        const float CorridorRadius=5.2f*RoomWidthScale;
        Collider landscapeCollider;
        Material terrainLive;
        Vector3[] sitePositions;
        float[] siteRadii;
        readonly List<(Vector3 a,Vector3 b)> landscapeEdges=new List<(Vector3,Vector3)>();
        public IEnumerable<(Vector3 a,Vector3 b)> LandscapeEdges => landscapeEdges;
        readonly Dictionary<(int a,int b),Vector3[]> paths=new Dictionary<(int,int),Vector3[]>();
        public IEnumerable<Vector3[]> LandscapePaths => paths.Values;
        public void PrepareLandscape(int seed)
        {
            paths.Clear();pools.Clear();sitePositions=new Vector3[Layout.Rooms.Count];siteRadii=new float[sitePositions.Length];
            var rng=new System.Random(TowerRoute.Seed(seed,0,0,7));
            for(int i=0;i<sitePositions.Length;i++)
            {
                var p=Layout.Rooms[i];
                sitePositions[i]=new Vector3(p.X*RoomSpacing+(i==0 ? 0 : ((float)rng.NextDouble()*6-3)*RoomWidthScale),0,p.Z*RoomSpacing+(i==0 ? 0 : ((float)rng.NextDouble()*6-3)*RoomWidthScale));
                siteRadii[i]=(14+(float)rng.NextDouble()*3)*RoomWidthScale;
            }
            EnlargeBossSite();
            for(int i=0;i<sitePositions.Length;i++) sitePositions[i]=SurfacePoint(sitePositions[i]);
            for(int i=0;i<sitePositions.Length;i++) foreach(int n in Layout.Rooms[i].Neighbors) if(n>i)
            {
                Vector3 a=Position(i),b=Position(n),side=Vector3.Cross(Vector3.up,(b-a).normalized);
                float bend=(3+(float)rng.NextDouble()*4)*RoomWidthScale;if(rng.Next(2)==0) bend=-bend;
                var points=new Vector3[19];
                for(int k=0;k<points.Length;k++) { float t=k/(float)(points.Length-1);points[k]=SurfacePoint(Vector3.Lerp(a,b,t)+side*Mathf.Sin(t*Mathf.PI)*bend); }
                paths[(i,n)]=points;
            }
            PlacePools(seed);
        }
        public float SiteRadius(int site) => siteRadii!=null && site>=0 && site<siteRadii.Length ? siteRadii[site] : 20;
        public float HeightAt(Vector3 point) => pools.Count==0 ? BaseHeightAt(point) : ApplyPools(point,BaseHeightAt(point));
        float BaseHeightAt(Vector3 point)
        {
            float nearest=float.MaxValue;Vector3 center=Vector3.zero;int nearestSite=-1;
            for(int i=0;i<sitePositions.Length;i++)
            { var site=sitePositions[i];float d=new Vector2(point.x-site.x,point.z-site.z).magnitude;if(d<nearest) { nearest=d;center=site;nearestSite=i; } }
            // A boss arena is level across its whole fighting floor, not just a landing pad.
            if(nearestSite==bossLandingSite) nearest=Mathf.Max(0,nearest-bossLanding);
            if(!MixedBiomes) return ReliefHeight(floorState.Biome,primaryBiome ? primaryBiome.ReliefScale : biome.ReliefScale,point,center,nearest);
            // Mixed floor: each zone keeps its own relief; the passage band blends the two.
            ZoneWeights(point,out int first,out int second,out float share);
            float height=ReliefHeight(zoneBiomes[first].Id,zoneBiomes[first].ReliefScale,point,center,nearest);
            if(share>0) height=Mathf.Lerp(height,ReliefHeight(zoneBiomes[second].Id,zoneBiomes[second].ReliefScale,point,center,nearest),share);
            return height;
        }
        float ReliefHeight(BiomeId relief,float scale,Vector3 point,Vector3 center,float nearest)
        {
            float height=BiomeRelief.Height(relief,point.x,point.z,floorState.TopologySeed);
            // Safe centers are level; wide smooth transitions blend them back into the biome relief.
            float plateau=BiomeRelief.Height(relief,center.x,center.z,floorState.TopologySeed);
            // A bounded grade joins the flat landing to the sampled relief. Multiplying a
            // height difference by a short smoothstep can double the grade at a route entrance.
            float distanceFromLanding = Mathf.Max(0, nearest - 3 * RoomWidthScale);
            float reach = .62f * (distanceFromLanding < 2 ? distanceFromLanding*distanceFromLanding*.25f : distanceFromLanding-1);
            float difference = height-plateau;
            float delta = Mathf.Abs(difference);
            float fillet = Mathf.Max(.24f - Mathf.Abs(delta-reach),0);
            float rise = Mathf.Max(0, Mathf.Min(delta,reach) - fillet*fillet/.96f);
            return (plateau + Mathf.Sign(difference)*rise)*scale;
        }
        public Vector3 SurfacePoint(Vector3 point,float lift=0) => new Vector3(point.x,HeightAt(point)+lift,point.z);
        Vector3 GroundOffset(Vector3 center,Vector3 offset) => SurfacePoint(center+new Vector3(offset.x*RoomWidthScale,0,offset.z*RoomWidthScale),offset.y);
        public Vector3 SurfaceNormal(Vector3 point)
        {
            const float d=.25f;
            return new Vector3((HeightAt(point-Vector3.right*d)-HeightAt(point+Vector3.right*d))/(2*d),1,
                (HeightAt(point-Vector3.forward*d)-HeightAt(point+Vector3.forward*d))/(2*d)).normalized;
        }
        static float DistanceXZ(Vector3 p,Vector3 a,Vector3 b)
        {
            p.y=a.y=b.y=0;Vector3 d=b-a;
            return Vector3.Distance(p,a+d*Mathf.Clamp01(Vector3.Dot(p-a,d)/Mathf.Max(.001f,d.sqrMagnitude)));
        }
        float SiteDistance(Vector3 point,int site)
        {
            Vector3 delta=point-sitePositions[site];
            float angle=Mathf.Atan2(delta.z,delta.x);
            float radius=siteRadii[site]+(Mathf.Sin(angle*3+site)*1.4f+Mathf.Cos(angle*5-site)*.7f)*RoomWidthScale;
            return new Vector2(delta.x,delta.z).magnitude-radius;
        }
        float LandscapeDistance(Vector3 point)
        {
            float distance=float.MaxValue;
            for(int i=0;i<sitePositions.Length;i++) distance=Mathf.Min(distance,SiteDistance(point,i));
            foreach(var path in paths.Values)
                for(int i=1;i<path.Length;i++) distance=Mathf.Min(distance,DistanceXZ(point,path[i-1],path[i])-CorridorRadius);
            return distance;
        }
        public bool OnLandscape(Vector3 point,float clearance=0)
        {
            // A clearance check only needs one surface that contains the point.
            float limit=-clearance-.8f;
            for(int i=0;i<sitePositions.Length;i++)
                if(SiteDistance(point,i)<limit) return true;
            if(limit<=-CorridorRadius) return false;
            foreach(var path in paths.Values)
                for(int i=1;i<path.Length;i++)
                    if(DistanceXZ(point,path[i-1],path[i])-CorridorRadius<limit) return true;
            return false;
        }
        bool NearRoute(Vector3 point,float width)
        {
            foreach(var path in paths.Values) for(int i=1;i<path.Length;i++) if(DistanceXZ(point,path[i-1],path[i])<width) return true;
            return false;
        }
        public bool CanTraverse(Vector3 from,Vector3 to,float radius)
        {
            int count=Mathf.Max(1,Mathf.CeilToInt(new Vector2(to.x-from.x,to.z-from.z).magnitude));
            Vector3 previous=SurfacePoint(from,1.6f);
            for(int i=0;i<=count;i++)
            {
                Vector3 p=Vector3.Lerp(from,to,i/(float)count);
                if(!OnLandscape(p,radius) || SurfaceNormal(p).y<.72f) return false;
                Vector3 current=SurfacePoint(p,1.6f),delta=current-previous;
                if(!ClearTerrainSegment(previous,current,radius)) return false;
                previous=current;
            }
            return true;
        }
        bool ClearTerrainSegment(Vector3 a,Vector3 b,float radius)
        {
            Vector3 d=b-a;if(d.sqrMagnitude<.0001f) return true;
            foreach(var hit in Physics.SphereCastAll(a,radius,d.normalized,d.magnitude,WorldMask,QueryTriggerInteraction.Ignore))
                if(hit.collider!=landscapeCollider || hit.normal.y<.72f) return false;
            return true;
        }
        Vector3 PathWaypoint(int a,int b,Vector3 from)
        {
            if(b<0 || a==b) return Position(a);
            var path=paths[a<b ? (a,b) : (b,a)];bool reversed=a>b;
            int closest=0;float best=float.MaxValue;
            for(int i=0;i<path.Length;i++) { float d=(path[i]-from).sqrMagnitude;if(d<best) { best=d;closest=i; } }
            return path[Mathf.Clamp(closest+(reversed ? -3 : 3),0,path.Length-1)];
        }
        // The red vertex channel controls shrub litter on the ground and the chance of a woody plant above it.
        internal static float ShrubDensity(Vector3 point) => Mathf.PerlinNoise(point.x*.04f+19,point.z*.04f+23);

        IEnumerable<float> BuildLandscape()
        {
            landscapeEdges.Clear();
            float margin=siteRadii.Max()+4*RoomWidthScale;
            float minX=sitePositions.Min(p=>p.x)-margin,maxX=sitePositions.Max(p=>p.x)+margin;
            float minZ=sitePositions.Min(p=>p.z)-margin,maxZ=sitePositions.Max(p=>p.z)+margin;
            const float step=1f;int nx=Mathf.CeilToInt((maxX-minX)/step),nz=Mathf.CeilToInt((maxZ-minZ)/step);
            var vertices=new List<Vector3>();var triangles=new List<int>();var normals=new List<Vector3>();var uvs=new List<Vector2>();var tangents=new List<Vector4>();var colors=new List<Color>();
            var masks=new List<Vector3>();var signs=new List<Vector3>();
            void Mask(Vector3 point)
            {
                // Per zone: its share here, and whether it sorts below its partner biome. The
                // shader dithers complementary halves of a shared noise field across the band.
                ZoneWeights(point,out int first,out int second,out float share);
                Vector3 m=Vector3.zero,s=Vector3.zero;
                m[first]=1-share;if(second!=first) m[second]+=share;
                if(MixedBiomes && second!=first)
                {
                    bool lower=(int)zoneBiomes[first].Id<(int)zoneBiomes[second].Id;
                    s[first]=lower ? 1 : 0;s[second]=lower ? 0 : 1;
                }
                masks.Add(m);signs.Add(s);
            }
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool top=false)
            {
                int start=vertices.Count;
                Vector3 face=Vector3.Cross(b-a,c-a).normalized;
                foreach(var point in new[]{a,b,c,d})
                {
                    vertices.Add(point);Vector3 n=top ? SurfaceNormal(point) : face;normals.Add(n);
                    Vector3 tangent=Vector3.Cross(n,Vector3.forward).normalized;if(tangent.sqrMagnitude<.1f) tangent=Vector3.right;
                    tangents.Add(new Vector4(tangent.x,tangent.y,tangent.z,-1));uvs.Add(new Vector2(point.x,point.z));
                    colors.Add(new Color(ShrubDensity(point),top ? RoutePaint(point) : 0,0,1));Mask(point);
                }
                triangles.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
            }
            void Polygon(List<Vector3> points)
            {
                int start=vertices.Count;
                foreach(var flat in points)
                {
                    Vector3 p=SurfacePoint(flat),n=SurfaceNormal(p);vertices.Add(p);normals.Add(n);
                    Vector3 t=Vector3.Cross(n,Vector3.forward).normalized;tangents.Add(new Vector4(t.x,t.y,t.z,-1));
                    uvs.Add(new Vector2(p.x,p.z));colors.Add(new Color(ShrubDensity(p),RoutePaint(p),0,1));Mask(p);
                }
                for(int i=1;i<points.Count-1;i++) triangles.AddRange(new[]{start,start+i,start+i+1});
            }
            var distanceField=new float[nx+1,nz+1];
            for(int gx=0;gx<=nx;gx++)
            {
                for(int gz=0;gz<=nz;gz++) distanceField[gx,gz]=LandscapeDistance(new Vector3(minX+gx*step,0,minZ+gz*step));
                if(gx%4==0) yield return .18f*gx/nx;
            }
            surfVertices.Clear();surfDistance.Clear();surfLight.Clear();surfTriangles.Clear();
            // Clip the surface to the continuous field so cliffs and shader veils share a smooth edge.
            for(int x=0;x<nx;x++) for(int z=0;z<nz;z++)
            {
                if(z==0) yield return .18f+.65f*x/nx;
                Vector3 a=new Vector3(minX+x*step,0,minZ+z*step);
                var corners=new[]{a,a+Vector3.forward*step,a+new Vector3(step,0,step),a+Vector3.right*step};
                var distances=new[]{distanceField[x,z],distanceField[x,z+1],distanceField[x+1,z+1],distanceField[x+1,z]};
                var polygon=new List<Vector3>();var cuts=new List<Vector3>();var inland=new List<float>();
                for(int i=0;i<4;i++)
                {
                    Vector3 p=corners[i],q=corners[(i+1)%4];float dp=distances[i],dq=distances[(i+1)%4];
                    if(dp<0) { polygon.Add(p);inland.Add(-dp); }
                    if((dp<0)!=(dq<0))
                    {
                        Vector3 cut=Vector3.Lerp(p,q,dp/(dp-dq));polygon.Add(cut);cuts.Add(cut);inland.Add(0);
                    }
                }
                if(polygon.Count<3) continue;
                Polygon(polygon);AddSurf(polygon,inland);
                for(int i=0;i<polygon.Count;i++)
                {
                    Vector3 p=polygon[i],q=polygon[(i+1)%polygon.Count];
                    if(cuts.Contains(p) && cuts.Contains(q))
                    { p=SurfacePoint(p);q=SurfacePoint(q);landscapeEdges.Add((p,q));Quad(q,p,p-Vector3.up*6,q-Vector3.up*6); }
                }
            }
            var mesh=new Mesh{name="Continuous winding landscape",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(mesh);
            mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.SetNormals(normals);mesh.SetTangents(tangents);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.RecalculateBounds();
            var go=new GameObject("Open biome terrain");go.transform.SetParent(generated,false);
            BuildSurf();
            yield return .85f;
            var material=TerrainMaterialFor(primaryBiome ? primaryBiome : biome);
            terrainLive=material;
            if(!MixedBiomes)
            {
                go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
                var single=go.AddComponent<MeshCollider>();single.sharedMesh=mesh;landscapeCollider=single;
                go.AddComponent<FootstepSurface>().SetTerrain(primaryBiome ? primaryBiome.Id : biome.Id, triangles, colors);
                zoneTerrain=new[]{material};SyncTerrainEffects();
                yield break;
            }
            // One physical surface; one visual subset per zone, overlapping only in the band.
            var collider=go.AddComponent<MeshCollider>();collider.sharedMesh=mesh;landscapeCollider=collider;
            go.AddComponent<FootstepSurface>().SetTerrain(primaryBiome.Id, triangles, colors);
            zoneTerrain=new Material[zoneBiomes.Length];
            for(int zone=0;zone<zoneBiomes.Length;zone++)
            {
                yield return .88f+.12f*zone/zoneBiomes.Length;
                var zoneMaterial=zone==0 ? material : TerrainMaterialFor(zoneBiomes[zone]);
                if(zone!=0) TrackWorldMaterial(zoneMaterial);
                if(zoneMaterial.HasProperty("_ZoneBlend")) { zoneMaterial.SetFloat("_ZoneBlend",1);zoneMaterial.SetColor("_ZoneSeam",Color.Lerp(zoneBiomes[zone].Accent,Color.white,.2f)); }
                zoneTerrain[zone]=zoneMaterial;
                var subset=ZoneSubset(zone,vertices,normals,tangents,uvs,colors,masks,signs,triangles);
                if(subset==null) continue;
                var target=zone==0 ? go : new GameObject("Open biome terrain / "+zoneBiomes[zone].Id);
                if(zone!=0) target.transform.SetParent(go.transform,false);
                target.AddComponent<MeshFilter>().sharedMesh=subset;target.AddComponent<MeshRenderer>().sharedMaterial=zoneMaterial;
            }
            SyncTerrainEffects();
        }
        Material[] zoneTerrain;
        Material TerrainMaterialFor(BiomeAsset source)
        {
            var material=source.TerrainMaterial ? new Material(source.TerrainMaterial) : CosmicVisuals.Material(source.Ground);
            if(material.HasProperty("_PathTint"))
            {
                material.SetColor("_PathTint",source.Id==BiomeId.StarCemetery ? new Color(.89f,.71f,.75f) : source.Id==BiomeId.Mycelium ? new Color(.56f,.46f,.38f) : new Color(.49f,.45f,.44f));
                material.SetFloat("_PathGlow",source.Id==BiomeId.StarCemetery ? .032f : .004f);
            }
            if(material.HasProperty("_BiomeStyle")) material.SetFloat("_BiomeStyle",(float)source.Id);
            return material;
        }
        Mesh ZoneSubset(int zone,List<Vector3> vertices,List<Vector3> normals,List<Vector4> tangents,List<Vector2> uvs,List<Color> colors,List<Vector3> masks,List<Vector3> signs,List<int> triangles)
        {
            var remap=new Dictionary<int,int>();
            var v=new List<Vector3>();var n=new List<Vector3>();var t=new List<Vector4>();var uv=new List<Vector2>();var c=new List<Color>();var tri=new List<int>();
            for(int i=0;i<triangles.Count;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],d=triangles[i+2];
                if(masks[a][zone]<=0 && masks[b][zone]<=0 && masks[d][zone]<=0) continue;
                foreach(int index in new[]{a,b,d})
                {
                    if(!remap.TryGetValue(index,out int mapped))
                    {
                        mapped=v.Count;remap[index]=mapped;
                        v.Add(vertices[index]);n.Add(normals[index]);t.Add(tangents[index]);uv.Add(uvs[index]);
                        var color=colors[index];color.b=masks[index][zone];color.a=signs[index][zone];c.Add(color);
                    }
                    tri.Add(mapped);
                }
            }
            if(tri.Count==0) return null;
            var mesh=new Mesh{name="Biome zone surface / "+zoneBiomes[zone].Id,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(mesh);
            mesh.SetVertices(v);mesh.SetTriangles(tri,0);mesh.SetNormals(n);mesh.SetTangents(t);mesh.SetUVs(0,uv);mesh.SetColors(c);mesh.RecalculateBounds();
            return mesh;
        }
        void SyncTerrainEffects()
        {
            float reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects ? 1 : 0;
            if(terrainLive && terrainLive.HasProperty("_ReducedEffects")) terrainLive.SetFloat("_ReducedEffects",reduced);
            if(zoneTerrain!=null) foreach(var m in zoneTerrain) if(m && m!=terrainLive && m.HasProperty("_ReducedEffects")) m.SetFloat("_ReducedEffects",reduced);
        }
    }
}
