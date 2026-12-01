using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Several biomes on one endless floor. Each site belongs to exactly one biome zone
    // (FloorBiomes); relief, ground surface, fog and fauna change across a soft band around
    // the bisector between zones, which always lies in the winding passage between two sites.
    public sealed partial class SectorWorld
    {
        // Half-width of the visible transition, measured along the passage, in metres.
        const float ZoneHalfBand=9;
        BiomeAsset primaryBiome;
        BiomeAsset[] zoneBiomes;   // distinct biomes of this floor, [0] = primary
        int[] siteZone;            // per site: index into zoneBiomes
        Color fogTarget,fogCurrent;
        bool fogInitialized;
        public bool MixedBiomes => zoneBiomes!=null && zoneBiomes.Length>1;
        public IEnumerable<BiomeId> FloorBiomes => zoneBiomes==null ? new[]{floorState.Biome} : zoneBiomes.Select(b=>b.Id);
        public BiomeId PrimaryBiome => floorState.Biome;
        public BiomeId RoomBiome(int room) => zoneBiomes!=null && siteZone!=null && room>=0 && room<siteZone.Length ? zoneBiomes[siteZone[room]].Id : floorState.Biome;
        BiomeAsset RoomBiomeAsset(int room) => zoneBiomes!=null && siteZone!=null && room>=0 && room<siteZone.Length ? zoneBiomes[siteZone[room]] : primaryBiome;

        void AssignZones()
        {
            AssignSiteZones();
            PlanRoomPatches();
        }
        void AssignSiteZones()
        {
            var catalog=AstralSession.Instance.Catalog;
            primaryBiome=catalog.Biome(floorState.Biome);
            zoneBiomes=new[]{primaryBiome};siteZone=new int[Layout.Rooms.Count];
            if(!floorState.Zoned || floorState.ZoneBiome==floorState.Biome) return;
            // From the fourth endless floor, some floors also hide a quiet third-biome pocket at the treasure leaf.
            BiomeId? pocket=null;
            var others=catalog.Biomes.Where(b=>b && b.Id!=floorState.Biome && b.Id!=floorState.ZoneBiome).Select(b=>b.Id).Distinct().ToArray();
            if(others.Length>0 && Layout.Rooms.Count>=10 && floorState.GlobalFloor>=4 && ((uint)floorState.DressingSeed>>7)%2==0) pocket=others[0];
            var ids=Astral.Core.FloorBiomes.Assign(Layout,floorState.Biome,floorState.ZoneBiome,floorState.ZoneAtExit,floorState.DressingSeed,pocket);
            var order=new List<BiomeId>{floorState.Biome};
            foreach(var id in ids) if(!order.Contains(id)) order.Add(id);
            zoneBiomes=order.Select(id=>catalog.Biome(id)).ToArray();
            for(int i=0;i<ids.Length;i++) siteZone[i]=order.IndexOf(ids[i]);
        }

        // The two nearest zones and the share of the second one. Exactly 0 deep inside a zone.
        void ZoneWeights(Vector3 point,out int first,out int second,out float secondShare)
        {
            first=0;second=0;secondShare=0;
            if(!MixedBiomes) return;
            // Hot path (HeightAt): at most three zones, no allocation.
            float best=float.MaxValue,next=float.MaxValue,n0=float.MaxValue,n1=float.MaxValue,n2=float.MaxValue;
            // Zone seeds: every site centre plus the biome patches inside rooms.
            bool seeded=zoneSeeds!=null;int seeds=seeded ? zoneSeeds.Length : sitePositions.Length;
            for(int i=0;i<seeds;i++)
            {
                float sx=seeded ? zoneSeeds[i].x : sitePositions[i].x,sz=seeded ? zoneSeeds[i].y : sitePositions[i].z;
                float dx=point.x-sx,dz=point.z-sz,d=dx*dx+dz*dz;
                int z=seeded ? seedZone[i] : siteZone[i];
                if(z==0) { if(d<n0) n0=d; } else if(z==1) { if(d<n1) n1=d; } else if(d<n2) n2=d;
            }
            for(int z=0;z<zoneBiomes.Length && z<3;z++)
            {
                float d=Mathf.Sqrt(z==0 ? n0 : z==1 ? n1 : n2);
                if(d<best) { next=best;second=first;best=d;first=z; }
                else if(d<next) { next=d;second=z; }
            }
            if(next==float.MaxValue) return;
            // The distance difference grows twice as fast as the offset from the bisector.
            float offset=(next-best)*.5f;
            float t=Mathf.Clamp01(offset/ZoneHalfBand);
            secondShare=.5f*(1-t*t*(3-2*t));
        }

        // Shares of every zone at a point: used for vertex masks, fog and the HUD.
        public float ZoneShare(Vector3 point,int zone)
        {
            if(!MixedBiomes) return zone==0 ? 1 : 0;
            ZoneWeights(point,out int a,out int b,out float w);
            return zone==a ? 1-w : zone==b ? w : 0;
        }

        public BiomeId BiomeAt(Vector3 point)
        {
            if(!MixedBiomes) return floorState.Biome;
            ZoneWeights(point,out int a,out _,out _);
            return zoneBiomes[a].Id;
        }

        void BlendZoneAtmosphere()
        {
            if(!primaryBiome) return;
            Color target=primaryBiome.Fog;
            if(MixedBiomes)
            {
                Vector3 viewer=AstralPlayer.Local ? AstralPlayer.Local.transform.position : Camera.main ? Camera.main.transform.position : Vector3.zero;
                ZoneWeights(viewer,out int a,out int b,out float w);
                target=Color.Lerp(zoneBiomes[a].Fog,zoneBiomes[b].Fog,w);
            }
            if(!fogInitialized) { fogCurrent=target;fogInitialized=true; }
            fogTarget=target;
            fogCurrent=Color.Lerp(fogCurrent,fogTarget,1-Mathf.Exp(-2.2f*Time.deltaTime));
            if(!MixedBiomes) return;
            RenderSettings.fogColor=fogCurrent;
            if(Camera.main) Camera.main.backgroundColor=fogCurrent*.65f;
        }

        // Threshold markers where a passage crosses from one zone into another: a pair of the
        // incoming biome's landmarks with its accent light, outside the walking lane.
        void BuildZoneThresholds()
        {
            if(!MixedBiomes) return;
            foreach(var entry in paths)
            {
                int a=entry.Key.a,b=entry.Key.b;
                if(siteZone[a]==siteZone[b]) continue;
                var path=entry.Value;
                int cross=path.Length/2;float bestShare=float.MaxValue;
                for(int k=1;k<path.Length-1;k++)
                {
                    float share=Mathf.Abs(ZoneShare(path[k],siteZone[a])-.5f);
                    if(share<bestShare) { bestShare=share;cross=k; }
                }
                Vector3 p=path[cross],forward=path[Mathf.Min(cross+1,path.Length-1)]-path[Mathf.Max(cross-1,0)];forward.y=0;
                if(forward.sqrMagnitude<.01f) continue;
                Vector3 side=Vector3.Cross(Vector3.up,forward.normalized);
                // The incoming biome is the zone farther from the arrival site.
                int deeper=Layout.Rooms[a].Depth>=Layout.Rooms[b].Depth ? a : b;
                var incoming=RoomBiomeAsset(deeper);var outgoing=RoomBiomeAsset(deeper==a ? b : a);
                Transform root=generated;
                generated=new GameObject("Biome threshold / "+outgoing.Id+" to "+incoming.Id).transform;generated.SetParent(root,false);
                var saved=biome;
                for(int s=-1;s<=1;s+=2)
                {
                    Vector3 q=SurfacePoint(p+side*s*(CorridorRadius-1.4f));
                    if(!OnLandscape(q,.4f)) q=SurfacePoint(p+side*s*(CorridorRadius-2.6f));
                    // Each side shows the biome that lies ahead of a traveller walking past it.
                    biome=incoming;
                    if(AstralSession.Instance.Catalog.Environment) PlaceEnvironment(WorldDecorationPolicy.StartLandmark(incoming.Id),q,.42f,s*35+cross*17,false);
                    EnvironmentFlux.Create(generated,q+Vector3.up*.4f,Color.Lerp(incoming.Accent,Color.white,.25f));
                    AccentLight(q+Vector3.up*1.6f,Color.Lerp(incoming.Accent,new Color(1,.85f,.7f),.35f),9,.7f);
                }
                biome=saved;
                generated=root;
            }
        }

        bool IsZoneThreshold(int a,int b) => MixedBiomes && siteZone[a]!=siteZone[b];
    }
}
