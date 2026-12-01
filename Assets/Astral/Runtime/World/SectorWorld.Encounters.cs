using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Room entry. A room is entered as soon as the hero stands anywhere inside its outline
    // except in a door lane that has not yet crossed its seal. The old test used a disc well
    // inside the outline, so a rim walk between two doors never started the encounter.
    public sealed partial class SectorWorld
    {
        // How far past a seal line the hero must be before the seal may close behind them.
        const float SealClearance=1.3f;
        readonly List<(int site,Vector3 center,Vector3 normal,Vector3 side)> sealPlanes=new List<(int,Vector3,Vector3,Vector3)>();
        FloorLayout sealPlanesLayout;

        void EnsureSealPlanes()
        {
            if(sealPlanesLayout==Layout && sealPlanes.Count>0) return;
            sealPlanes.Clear();sealPlanesLayout=Layout;
            if(Layout==null || sitePositions==null) return;
            for(int site=0;site<sitePositions.Length;site++)
                foreach(int neighbor in Layout.Rooms[site].Neighbors)
                {
                    if(!paths.TryGetValue(site<neighbor ? (site,neighbor) : (neighbor,site),out var path)) continue;
                    if(site>neighbor) path=path.Reverse().ToArray();
                    // Same crossing as BuildCombatSeal: where the passage leaves the seal radius.
                    float radius=siteRadii[site]-2.5f*RoomWidthScale;int at=1;
                    while(at<path.Length-1 && new Vector2(path[at].x-Position(site).x,path[at].z-Position(site).z).magnitude<radius) at++;
                    float previous=new Vector2(path[at-1].x-Position(site).x,path[at-1].z-Position(site).z).magnitude;
                    float next=new Vector2(path[at].x-Position(site).x,path[at].z-Position(site).z).magnitude;
                    Vector3 center=Vector3.Lerp(path[at-1],path[at],Mathf.InverseLerp(previous,next,radius));
                    Vector3 direction=path[at]-path[at-1];direction.y=0;
                    if(direction.sqrMagnitude<.0001f) continue;
                    direction.Normalize();
                    sealPlanes.Add((site,center,direction,Vector3.Cross(Vector3.up,direction)));
                }
        }

        // The site whose encounter this point starts, or -1 (passages, door lanes, outside).
        public int EncounterRoomAt(Vector3 point)
        {
            if(Layout==null || sitePositions==null || Mathf.Abs(point.y-HeightAt(point))>12) return -1;
            EnsureSealPlanes();
            int best=-1;float deepest=-.6f;
            for(int site=0;site<sitePositions.Length;site++)
            {
                float depth=SiteDistance(point,site);
                if(depth>=deepest) continue;
                bool inDoor=false;
                foreach(var plane in sealPlanes)
                {
                    if(plane.site!=site) continue;
                    Vector3 offset=point-plane.center;offset.y=0;
                    if(Vector3.Dot(offset,plane.normal)>-SealClearance && Mathf.Abs(Vector3.Dot(offset,plane.side))<CorridorRadius+2) { inDoor=true;break; }
                }
                if(inDoor) continue;
                deepest=depth;best=site;
            }
            return best;
        }

        // Strictly on the inner side of every seal of the site: safe to close them all.
        public bool InsideSeals(int site,Vector3 point,float margin=.8f)
        {
            if(Layout==null || site<0 || site>=sitePositions.Length || SiteDistance(point,site)>-.3f) return false;
            EnsureSealPlanes();
            foreach(var plane in sealPlanes)
            {
                if(plane.site!=site) continue;
                Vector3 offset=point-plane.center;offset.y=0;
                if(Vector3.Dot(offset,plane.normal)>-margin) return false;
            }
            return true;
        }

        // A free point inside the seals near the given position.
        public Vector3 InnerPoint(int site,Vector3 near,float radius=.55f)
        {
            EnsureSealPlanes();
            Vector3 center=Position(site),offset=near-center;offset.y=0;
            float limit=siteRadii[site]-7*RoomWidthScale;
            foreach(var plane in sealPlanes) if(plane.site==site)
            {
                Vector3 c=plane.center-center;c.y=0;
                limit=Mathf.Min(limit,Mathf.Abs(Vector3.Dot(c,plane.normal))-3);
            }
            limit=Mathf.Max(3,limit);
            if(offset.magnitude>limit) offset=offset.normalized*limit;
            return FindOpenPoint(site,center+offset,radius)+Vector3.up*.2f;
        }

        // Just outside a site's door, on the passage from its first neighbour.
        public Vector3 ApproachPoint(int site)
        {
            if(Layout==null || Layout.Rooms[site].Neighbors.Count==0) return SurfacePoint(Position(site),.3f);
            int n=Layout.Rooms[site].Neighbors[0];
            var path=paths[site<n ? (site,n) : (n,site)];bool fromSite=site<n;
            for(int k=0;k<path.Length;k++)
            {
                var p=path[fromSite ? k : path.Length-1-k];
                if(EncounterRoomAt(p)!=site && RoomAt(p)!=site) return SurfacePoint(p,.3f);
            }
            return SurfacePoint(path[path.Length/2],.3f);
        }
    }
}
