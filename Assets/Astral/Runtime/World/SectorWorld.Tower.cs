using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        readonly List<(int room,GameObject root)> modules=new List<(int,GameObject)>();
        readonly Dictionary<(int room,int radius),NavigationGrid> navigation=new Dictionary<(int,int),NavigationGrid>();
        readonly List<Mesh> combinedMeshes=new List<Mesh>();
        // ±30 m includes the largest 25.5 m site and its 3.15 m irregular silhouette, at a 1 m step.
        const int NavSize=61;
        const int NavHalf=NavSize/2;
        const int WorldMask=~(1<<2);
        enum CellState : byte { Unknown, Blocked, Open }
        sealed class NavigationGrid
        {
            public readonly Vector3 Center;
            public readonly float Radius;
            public readonly CellState[] Cells=new CellState[NavSize*NavSize];
            public NavigationGrid(Vector3 center,float radius) { Center=center;Radius=radius; }
        }

        public Vector3 Route(Vector3 from,Vector3 target,float radius=.65f)
        {
            int room=NearestRoom(from);
            if(room!=NearestRoom(target)) target=PathWaypoint(room,Layout.NextOnPath(room,NearestRoom(target)),from);
            Vector3 delta=target-from;delta.y=0;
            if(CanTraverse(from,target,radius)) return target;
            var grid=Navigation(room,radius);Vector3 center=grid.Center;
            int start=NearestCell(from,grid),end=NearestCell(target,grid);
            if(start<0 || end<0) return from;
            var parent=new int[grid.Cells.Length];for(int i=0;i<parent.Length;i++) parent[i]=-1;
            var queue=new Queue<int>();queue.Enqueue(end);parent[end]=end;
            while(queue.Count>0 && parent[start]<0)
            {
                int current=queue.Dequeue(),x=current%NavSize,z=current/NavSize;
                foreach(int next in new[]{x>0 ? current-1 : -1,x<NavSize-1 ? current+1 : -1,z>0 ? current-NavSize : -1,z<NavSize-1 ? current+NavSize : -1})
                {
                    if(next<0 || parent[next]>=0 || !CellIsOpen(grid,next)) continue;
                    parent[next]=current;queue.Enqueue(next);
                }
            }
            if(parent[start]<0) return from;
            int step=start;
            // Skip visible grid points to avoid oscillating at cell edges.
            for(int n=0;n<parent.Length;n++)
            {
                Vector3 point=SurfacePoint(center+CellPoint(step)),d=point-from;d.y=0;
                if(!CanTraverse(from,point,radius)) break;
                if(step==end) return point;
                int next=parent[step];
                Vector3 nextPoint=SurfacePoint(center+CellPoint(next)),toNext=nextPoint-from;toNext.y=0;
                if(!CanTraverse(from,nextPoint,radius)) return point;
                step=next;
            }
            return SurfacePoint(center+CellPoint(step));
        }
        NavigationGrid Navigation(int room,float radius)
        {
            int key=Mathf.CeilToInt(radius*10);
            if(!navigation.TryGetValue((room,key),out var grid))
                navigation[(room,key)]=grid=new NavigationGrid(Position(room),key*.1f);
            return grid;
        }
        bool CellIsOpen(NavigationGrid grid,int cell)
        {
            var state=grid.Cells[cell];
            if(state!=CellState.Unknown) return state==CellState.Open;
            // A spawn or a tactical position usually needs only a few cells.
            Vector3 point=grid.Center+CellPoint(cell);
            float radius=grid.Radius;
            bool open=OnLandscape(point,radius) && SurfaceNormal(point).y>.72f &&
                !Physics.OverlapBox(SurfacePoint(point,1.6f),new Vector3(radius,1.3f,radius),
                    Quaternion.identity,WorldMask,QueryTriggerInteraction.Ignore).Any(c=>c!=landscapeCollider);
            grid.Cells[cell]=open ? CellState.Open : CellState.Blocked;
            return open;
        }
        static Vector3 CellPoint(int i) => new Vector3(i%NavSize-NavHalf,0,i/NavSize-NavHalf);
        int NearestCell(Vector3 point,NavigationGrid grid)
        {
            Vector3 local=point-grid.Center;
            int centerX=Mathf.RoundToInt(Mathf.Clamp(local.x,-NavHalf,NavHalf))+NavHalf;
            int centerZ=Mathf.RoundToInt(Mathf.Clamp(local.z,-NavHalf,NavHalf))+NavHalf;
            int result=-1;
            float best=float.MaxValue;

            void Consider(int x,int z)
            {
                int cell=z*NavSize+x;
                float dx=x-NavHalf-local.x,dz=z-NavHalf-local.z;
                float distance=dx*dx+dz*dz;
                // Keep the same row-major tie break as the exhaustive search.
                if((distance<best || (distance==best && cell<result)) && CellIsOpen(grid,cell))
                { result=cell;best=distance; }
            }

            Consider(centerX,centerZ);
            int lastRing=Mathf.Max(Mathf.Max(centerX,NavSize-1-centerX),Mathf.Max(centerZ,NavSize-1-centerZ));
            for(int ring=1;ring<=lastRing;ring++)
            {
                // Every cell in this ring or beyond is at least this far along one axis.
                float minDistance=ring-.5f;
                if(best<minDistance*minDistance) break;
                int left=centerX-ring,right=centerX+ring,bottom=centerZ-ring,top=centerZ+ring;
                for(int x=Mathf.Max(0,left);x<=Mathf.Min(NavSize-1,right);x++)
                {
                    if(bottom>=0) Consider(x,bottom);
                    if(top<NavSize) Consider(x,top);
                }
                for(int z=Mathf.Max(0,bottom+1);z<=Mathf.Min(NavSize-1,top-1);z++)
                {
                    if(left>=0) Consider(left,z);
                    if(right<NavSize) Consider(right,z);
                }
            }
            return result;
        }
        public Vector3 FindOpenPoint(int room,Vector3 desired,float radius,float clearance=.1f)
        {
            var grid=Navigation(room,radius);
            int cell=NearestCell(desired,grid);
            return cell<0 ? grid.Center+Vector3.up*clearance : SurfacePoint(grid.Center+CellPoint(cell),clearance);
        }
        public Vector3 ReachablePoint(Vector3 from,Vector3 target,float radius)
        {
            Vector3 previous=SurfacePoint(from,1.6f),end=target;
            int steps=Mathf.Max(1,Mathf.CeilToInt(new Vector2(target.x-from.x,target.z-from.z).magnitude/.4f));
            for(int i=1;i<=steps;i++)
            {
                Vector3 p=Vector3.Lerp(from,end,i/(float)steps),current=SurfacePoint(p,1.6f),d=current-previous;
                if(!OnLandscape(p,radius) || SurfaceNormal(p).y<.72f || !ClearTerrainSegment(previous,current,radius))
                    return SurfacePoint(Vector3.Lerp(from,end,(i-1)/(float)steps));
                previous=current;
            }
            return SurfacePoint(end);
        }
        void DressRoom(int room,System.Random rng)
        {
            if(AstralSession.Instance.Catalog.Environment) { DressReferenceSite(room,rng);return; }
            Vector3 p=Position(room);int module=room==0 ? 0 : (int)((uint)TowerRoute.Seed(floorState.DressingSeed,room,0,5)%4);
            // Full width door lanes and arrival zone are shared by every module.
            if(module==2)
                Block("Central island / route around",GroundOffset(p,new Vector3(3.7f,1.4f,3.7f)),new Vector3(3.3f,2.8f,3.3f),Wall);
            if(module==3)
                for(int side=-1;side<=1;side+=2)
                    Block("Fork divider",GroundOffset(p,new Vector3(side*6,1.1f,4.8f)),new Vector3(1.6f,2.2f,3),Wall);
            for(int i=0;i<20;i++)
            {
                float angle=(float)rng.NextDouble()*Mathf.PI*2, r=(8+(float)rng.NextDouble()*6)*RoomWidthScale;
                float x=Mathf.Cos(angle)*r,z=Mathf.Sin(angle)*r;
                Vector3 q=SurfacePoint(p+new Vector3(x,0,z));
                if(!OnLandscape(q,2) || NearRoute(q,4*RoomWidthScale) || InActivityClearing(room,q)) continue;
                if(biome.Id==BiomeId.StarCemetery)
                {
                    // Low dunes, partly buried coffins, and vertical soul trails.
                    if(i%3==0) Block("Buried coffin",q+Vector3.up*.3f,new Vector3(1.2f,.6f,2.3f),Wall,Quaternion.Euler(0,i*37,0));
                    if(i%4==0) SoulTrail(q+Vector3.up*.5f);
                }
                else if(biome.Id==BiomeId.Mycelium)
                {
                    float h=.8f+(float)rng.NextDouble()*1.2f;
                    Primitive(PrimitiveType.Cylinder,"Decor mushroom stem",q+Vector3.up*h*.5f,new Vector3(.25f,h*.5f,.25f),new Color(.42f,.5f,.38f));
                    Primitive(PrimitiveType.Sphere,"Decor mushroom cap",q+Vector3.up*h,new Vector3(1.5f,.65f,1.5f),biome.Accent);
                    for(int b=0;b<3;b++) Primitive(PrimitiveType.Sphere,"Decor spore blister",q+new Vector3((b-1)*.4f,h+.25f,.2f),Vector3.one*.35f,new Color(.75f,.8f,.45f));
                }
                else
                {
                    float h=.6f+(i%3)*.5f;
                    Block("Stacked waste crate",q+Vector3.up*h*.5f,new Vector3(1.8f,h,1.8f),Color.Lerp(Wall,biome.Accent,.1f*(i%4)));
                    if(i%3==0)
                    {
                        Primitive(PrimitiveType.Cylinder,"Decor glass waste container",q+Vector3.up*(h+.6f),new Vector3(.7f,.6f,.7f),new Color(.32f,.46f,.43f));
                        Primitive(PrimitiveType.Cylinder,"Decor glowing waste",q+Vector3.up*(h+.9f),new Vector3(.54f,.15f,.54f),new Color(.61f,.88f,.39f));
                    }
                    if(i%4==0) Block("Broken cleaner chassis",q+new Vector3(1.3f,.22f,0),new Vector3(1.2f,.44f,.8f),new Color(.35f,.42f,.45f),Quaternion.Euler(0,i*23,12),false);
                }
            }
            AddAtmosphere(p,rng);
            if(module==1 && room!=0)
                for(int i=0;i<3;i++) Block("Rubble passage",GroundOffset(p,new Vector3(-5-i, .5f+i*.15f,3+i*.6f)),new Vector3(1.4f,1+i*.3f,1.3f),Wall);
        }
        void AddAtmosphere(Vector3 center,System.Random rng)
        {
            BiomeAtmosphere.Create(generated,new[]{center},biome.Id,false);
        }
        void Primitive(PrimitiveType type,string label,Vector3 position,Vector3 scale,Color color)
        {
            var go=CosmicVisuals.Primitive(type,label,generated,position,scale,color,false);
            var renderer=go.GetComponent<Renderer>();Destroy(renderer.sharedMaterial);
            if(!materials.TryGetValue(color,out var material)) { material=CosmicVisuals.Material(color);materials.Add(color,material); }
            renderer.sharedMaterial=material;
        }
        void SoulTrail(Vector3 point)
        {
            EnvironmentFlux.Create(generated,point,new Color(.78f,.59f,1));
        }
        void BuildTransition()
        {
            Transform root=generated;generated=portal;
            if(floorState.LocalFloor==1)
            {
                Block("Lift platform",PortalPosition,new Vector3(4,.25f,4),Wall,Quaternion.identity,false);
                foreach(int side in new[]{-1,1}) Block("Lift rail",PortalPosition+new Vector3(side*2,3,1.8f),new Vector3(.25f,6,.25f),biome.Accent,default,false);
                Block("Lift crossbeam",PortalPosition+new Vector3(0,6,1.8f),new Vector3(4.3f,.3f,.3f),Wall,default,false);
            }
            else
            {
                var ring=CosmicVisuals.Line("Vertical biome portal",portal,biome.Accent,.22f);ring.positionCount=49;
                for(int i=0;i<49;i++) { float a=i*Mathf.PI*2/48;ring.SetPosition(i,PortalPosition+new Vector3(Mathf.Cos(a)*2.2f,2.5f+Mathf.Sin(a)*2.2f,0)); }
            }
            generated=root;
        }
        void BuildTower(System.Random rng)
        {
            if(AstralSession.Instance.Catalog.Environment) { BuildReferenceTower();return; }
            float minX=sitePositions.Min(p=>p.x)-25*RoomWidthScale,maxX=sitePositions.Max(p=>p.x)+25*RoomWidthScale;
            float minZ=sitePositions.Min(p=>p.z)-25*RoomWidthScale,maxZ=sitePositions.Max(p=>p.z)+25*RoomWidthScale;
            foreach(float x in new[]{minX,maxX})
            foreach(float z in new[]{minZ,maxZ}) Block("Tower structural shaft",new Vector3(x,45,z),new Vector3(6,130,6),Wall);
            for(int y=25;y<120;y+=22)
            {
                Block("Distant tower level",new Vector3((minX+maxX)*.5f,y,maxZ),new Vector3(maxX-minX,1.5f,6),Wall,default,false);
                for(int i=0;i<24;i++)
                    Block(i%4==0 ? "Distant machine glint" : "Distant window",new Vector3(Mathf.Lerp(minX,maxX,i/23f),y+2,maxZ-3.1f),new Vector3(.35f,.5f,.08f),biome.Accent,default,false);
            }
        }
        void CullModules()
        {
            var players=RunDirector.Players;var camera=Camera.main;
            foreach(var module in modules)
            {
                Vector3 center=Position(module.room);
                bool visible=players.Length>0 ? players.Any(p=>(p.transform.position-center).sqrMagnitude<105*105) : !camera || (camera.transform.position-center).sqrMagnitude<105*105;
                if(module.root.activeSelf!=visible) module.root.SetActive(visible);
            }
        }
        static readonly int RequiresVesselSpace=Shader.PropertyToID("_RequiresVesselSpace");
        void CombineDecoration()
        {
            var filters=new List<MeshFilter>();
            var parts=new List<(MeshFilter filter,int submesh,Material material)>();
            foreach(var filter in generated.GetComponentsInChildren<MeshFilter>())
            {
                if(!filter.name.StartsWith("Decor ")) continue;
                var mats=filter.GetComponent<Renderer>().sharedMaterials;
                // Optical depth and sorting depend on the individual vessel transform.
                if(mats.Any(m=>m && m.HasProperty(RequiresVesselSpace))) continue;
                filters.Add(filter);
                for(int i=0;i<filter.sharedMesh.subMeshCount && i<mats.Length;i++) if(mats[i]) parts.Add((filter,i,mats[i]));
            }
            foreach(var group in parts.GroupBy(p=>p.material))
            {
                var mesh=new Mesh{name="Biome decoration batch",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(mesh);
                mesh.CombineMeshes(group.Select(p=>new CombineInstance{mesh=p.filter.sharedMesh,subMeshIndex=p.submesh,transform=generated.worldToLocalMatrix*p.filter.transform.localToWorldMatrix}).ToArray());
                var go=new GameObject("Batched decorations");go.transform.SetParent(generated,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=group.Key;
            }
            foreach(var filter in filters) Destroy(filter.gameObject);
        }
    }
}
