using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Boss rooms: twice the floor area of an ordinary site, pushed away from their single
    // neighbour so the gap to it stays the same. The fighting floor in the middle is kept
    // clear; the room is framed by a ring of props in the boss's theme that marks the arena
    // edge, gives cover near the rim and never blocks the boss's own patterns.
    public sealed partial class SectorWorld
    {
        public const float BossRoomScale=1.41421356f; // linear scale for x2 area

        bool BossSite(int site) =>
            Layout!=null && site==Layout.End &&
            (Layout.Rooms[site].Kind==RoomKind.Boss || CibariusArena.Hosts(this,floorState) || KaraxArena.Hosts(this,floorState) || AnomalyArena.Hosts(this,floorState));

        public bool IsBossArena(int site) => siteRadii!=null && site>=0 && site<siteRadii.Length && BossSite(site);

        // Karax walks a ring inside his room; a larger room gives more room to dodge his
        // dash, but the ring stays tight enough for his orbiting planets to read.
        public float KaraxArenaRadius(int site) => Mathf.Clamp(SiteRadius(site)-5,12,24);

        // The open fighting floor: nothing solid is placed inside it.
        public float BossArenaRadius(int site)
        {
            if(KaraxArena.Hosts(this,floorState) || AnomalyArena.Hosts(this,floorState)) return KaraxArenaRadius(site)+1.5f;
            if(CibariusArena.Hosts(this,floorState)) return CibariusArena.ReflectorRadius+CibariusArena.ReflectorReach+3;
            return SiteRadius(site)*.62f;
        }

        // Called from PrepareLandscape once the ordinary positions are known.
        int bossLandingSite=-1;float bossLanding;
        void EnlargeBossSite()
        {
            int end=Layout.End;bossLandingSite=-1;
            if(!BossSite(end)) return;
            float baseRadius=siteRadii[end];
            siteRadii[end]=baseRadius*BossRoomScale;
            bossLandingSite=end;bossLanding=Mathf.Max(0,BossArenaRadius(end)*.9f-3*RoomWidthScale);
            var neighbors=Layout.Rooms[end].Neighbors;
            if(neighbors.Count==0) return;
            Vector3 away=sitePositions[end]-sitePositions[neighbors[0]];away.y=0;
            if(away.sqrMagnitude>.01f) sitePositions[end]+=away.normalized*(siteRadii[end]-baseRadius);
        }

        bool InBossArena(int room,Vector3 point)
        {
            if(!IsBossArena(room)) return false;
            Vector3 d=point-Position(room);d.y=0;
            return d.magnitude<BossArenaRadius(room);
        }

        // Which way the lanes of the sorting platform run: in from the entrance.
        public Vector3 SortingAxis(int site)
        {
            Vector3 axis=Position(site)-ApproachPoint(site);axis.y=0;
            return axis.sqrMagnitude>1 ? axis.normalized : Vector3.forward;
        }
        // The platform of the three anomalies: plates and walkways laid over the terrain.
        void BuildSortingDeck(int site)
        {
            var shader=Resources.Load<Shader>("Anomalies/AnomalyDeck");
            if(!shader) return;
            Vector3 center=Position(site),axis=SortingAxis(site),side=Vector3.Cross(Vector3.up,axis);
            float arena=KaraxArenaRadius(site),radius=arena+2.5f;const float cell=.8f;
            int n=Mathf.CeilToInt(radius/cell);int row=n*2+1;
            var vertices=new Vector3[row*row];var uv=new Vector2[vertices.Length];var normals=new Vector3[vertices.Length];
            var triangles=new List<int>();
            for(int y=0;y<row;y++) for(int x=0;x<row;x++)
            {
                float u=(x-n)*cell,v=(y-n)*cell;int i=y*row+x;
                Vector3 p=center+axis*u+side*v;
                vertices[i]=SurfacePoint(p,.05f);normals[i]=SurfaceNormal(p);uv[i]=new Vector2(u,v);
                if(x+1<row && y+1<row && u*u+v*v<radius*radius) { triangles.Add(i);triangles.Add(i+1);triangles.Add(i+row);triangles.Add(i+1);triangles.Add(i+row+1);triangles.Add(i+row); }
            }
            var mesh=new Mesh{name="Sorting deck",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
            var deck=new GameObject("Decor sorting deck"){layer=2};deck.transform.SetParent(generated,false);
            deck.AddComponent<MeshFilter>().sharedMesh=mesh;
            var material=new Material(shader);float gap=AnomalyArena.LaneGap(arena);
            material.SetFloat("_Gap",gap);material.SetFloat("_Walk",gap*.5f-AnomalyArena.SeamHalf-.1f);material.SetFloat("_Radius",radius);
            TrackWorldMaterial(material);
            deck.AddComponent<MeshRenderer>().sharedMaterial=material;
        }

        void DressBossArena(int site,System.Random rng)
        {
            Vector3 center=Position(site);
            var occupied=new List<Vector3>();
            DressLocationShoulders(site,occupied);
            float arena=BossArenaRadius(site),rim=SiteRadius(site);
            float ringRadius=Mathf.Lerp(arena+2.2f,rim-2.5f,.45f);
            bool karax=KaraxArena.Hosts(this,floorState),cibarius=CibariusArena.Hosts(this,floorState);
            int count=karax ? 12 : 10;
            float phase=(float)rng.NextDouble()*Mathf.PI*2;
            bool anomalies=AnomalyArena.Hosts(this,floorState);
            if(anomalies) BuildSortingDeck(site);
            Color glow=anomalies ? new Color(.5f,1,.6f) : karax ? new Color(.72f,.5f,1) : cibarius ? new Color(.62f,1,.55f) : biome.Accent;
            int placed=0;
            for(int k=0;k<count;k++)
            {
                float angle=phase+k*Mathf.PI*2/count;
                Vector3 dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Vector3 p=SurfacePoint(center+dir*ringRadius);
                // Door lanes stay open; the ring is a frame, not a wall.
                if(!OnLandscape(p,1.2f) || NearRoute(p,5.6f*RoomWidthScale) || occupied.Any(c=>(new Vector2(p.x-c.x,p.z-c.z)).sqrMagnitude<16)) continue;
                float yaw=angle*Mathf.Rad2Deg+90;
                Transform prop;
                if(karax)
                {
                    // An orbit of standing stones and crystals: Karax devours orbits.
                    switch(k%3)
                    {
                        case 0: prop=TiltedProp("StellarRemnant",p,1.35f,yaw,-3,4,.45f);break;
                        case 1: prop=PlaceEnvironment("CrystalCluster",p,1.05f,yaw);break;
                        default: prop=PlaceEnvironment("RockCluster",p,.9f,yaw);break;
                    }
                    if(prop && k%3==0) EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Soul);
                }
                else if(cibarius)
                {
                    // A fairy ring: the mycelium grows around the arena the bell commands.
                    switch(k%3)
                    {
                        case 0: prop=PlaceEnvironment("GiantMushroom",p,.78f+(float)rng.NextDouble()*.2f,yaw);break;
                        case 1: prop=PlaceEnvironment("MushroomCluster",p,1.1f,yaw);break;
                        default: prop=PlaceEnvironment("MyceliumRock",p,.85f,yaw);break;
                    }
                    if(prop && k%3==0) EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Spores);
                }
                else if(anomalies)
                {
                    // The chute's pipes and green flasks stand around the sorting platform.
                    switch(k%3)
                    {
                        case 0: prop=PlaceEnvironment("WasteTank",p,1.15f,yaw);break;
                        case 1: prop=TiltedProp("BrokenDuct",p,1.35f,yaw,-5,4,.4f);break;
                        default: prop=TiltedProp("ScrapHeap",p,.95f,yaw,2,-2,.14f);break;
                    }
                    if(prop && k%3==0) EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Vent);
                }
                else prop=PlaceEnvironment(WorldDecorationPolicy.Decoration(biome.Id,k),p,.95f,yaw);
                occupied.Add(p);placed++;
                // Every other ring stone carries a low light that outlines the arena at night.
                if(k%2==0) AccentLight(p+Vector3.up*1.4f-dir*1.2f,glow,9,.75f);
            }
            // The entrance is framed by two lamps so the way in reads from the arena centre.
            if(Layout.Rooms[site].Neighbors.Count>0)
            {
                Vector3 entry=ApproachPoint(site)-center;entry.y=0;
                if(entry.sqrMagnitude>.01f)
                {
                    entry.Normalize();Vector3 side=Vector3.Cross(Vector3.up,entry);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Vector3 lamp=SurfacePoint(center+entry*(rim-4)+side*s*4.2f*RoomWidthScale);
                        if(!OnLandscape(lamp,1)) continue;
                        PlaceEnvironment("Beacon",lamp,.9f,0,false);
                        AccentLight(lamp+Vector3.up*1.7f,new Color(1,.64f,.38f),12,.8f);
                    }
                }
            }
            AddAtmosphere(center,rng);
            DressPolishSite(site);
        }
    }
}
