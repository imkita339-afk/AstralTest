using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // One room can hold one to three biomes. Besides its own zone, a room may carry one or two
    // biome patches: extra zone seeds set towards the room's outer rim, away from its doors.
    // Relief, ground surface, boundary, fog and decoration all follow the shared zone field.
    // Deterministic from the floor state, so every peer builds the same patches.
    public sealed partial class SectorWorld
    {
        readonly List<(int room,int zone,float angle,float reach)> zonePatches=new List<(int,int,float,float)>();
        Vector2[] zoneSeeds;
        int[] seedZone;

        public IEnumerable<BiomeId> RoomBiomes(int room)
        {
            var main=RoomBiome(room);
            yield return main;
            foreach(var patch in zonePatches)
                if(patch.room==room && zoneBiomes[patch.zone].Id!=main) yield return zoneBiomes[patch.zone].Id;
        }
        public int RoomBiomeCount(int room) => RoomBiomes(room).Distinct().Count();

        void PlanRoomPatches()
        {
            zonePatches.Clear();zoneSeeds=null;seedZone=null;
            var catalog=AstralSession.Instance.Catalog;
            var all=catalog.Biomes.Where(b=>b).Select(b=>b.Id).Distinct().ToList();
            if(all.Count<2 || Layout==null) return;
            var order=zoneBiomes.Select(b=>b.Id).ToList();
            for(int room=1;room<Layout.Rooms.Count;room++)
            {
                var rng=new System.Random(TowerRoute.Seed(floorState.DressingSeed,room,0,64));
                double roll=rng.NextDouble();
                int count=roll<.35 ? 1 : roll<.8 ? 2 : 3;
                count=Mathf.Min(count,all.Count);
                if(count<=1) continue;
                var main=RoomBiome(room);
                // The floor's neighbouring zone comes first, so patches read as its outskirts.
                var others=order.Where(b=>b!=main).Concat(all.Where(b=>b!=main && !order.Contains(b)).OrderBy(_=>rng.Next())).Distinct().ToList();
                var taken=new List<float>();
                var site=Layout.Rooms[room];
                foreach(int n in site.Neighbors) taken.Add(Mathf.Atan2(Layout.Rooms[n].Z-site.Z,Layout.Rooms[n].X-site.X));
                for(int p=0;p<count-1 && p<others.Count;p++)
                {
                    float angle=OpenAngle(taken,rng);taken.Add(angle);
                    if(!order.Contains(others[p])) order.Add(others[p]);
                    zonePatches.Add((room,order.IndexOf(others[p]),angle,.56f+(float)rng.NextDouble()*.12f));
                }
            }
            if(order.Count!=zoneBiomes.Length) zoneBiomes=order.Select(id=>catalog.Biome(id)).ToArray();
        }

        // The direction farthest from every door and earlier patch, with a little jitter.
        static float OpenAngle(List<float> taken,System.Random rng)
        {
            float best=0,bestScore=float.MinValue;
            for(int i=0;i<24;i++)
            {
                float angle=i*Mathf.PI*2/24;float gap=Mathf.PI;
                foreach(float t in taken) gap=Mathf.Min(gap,Mathf.Abs(Mathf.DeltaAngle(angle*Mathf.Rad2Deg,t*Mathf.Rad2Deg))*Mathf.Deg2Rad);
                float score=gap+(float)rng.NextDouble()*.35f;
                if(score>bestScore) { bestScore=score;best=angle; }
            }
            return best;
        }

        void BuildZoneSeeds()
        {
            zoneSeeds=null;seedZone=null;
            if(!MixedBiomes || siteZone==null) return;
            var seeds=new List<Vector2>();var zones=new List<int>();
            for(int i=0;i<sitePositions.Length;i++) { seeds.Add(new Vector2(sitePositions[i].x,sitePositions[i].z));zones.Add(siteZone[i]); }
            foreach(var patch in zonePatches)
            {
                Vector2 c=new Vector2(sitePositions[patch.room].x,sitePositions[patch.room].z);
                seeds.Add(c+new Vector2(Mathf.Cos(patch.angle),Mathf.Sin(patch.angle))*siteRadii[patch.room]*patch.reach);
                zones.Add(patch.zone);
            }
            zoneSeeds=seeds.ToArray();seedZone=zones.ToArray();
        }

        public Vector3 PatchPoint(int index)
        {
            var patch=zonePatches[index];
            return SurfacePoint(Position(patch.room)+new Vector3(Mathf.Cos(patch.angle),0,Mathf.Sin(patch.angle))*siteRadii[patch.room]*patch.reach);
        }

        BiomeAsset ZoneAssetAt(Vector3 point)
        {
            if(!MixedBiomes) return biome;
            ZoneWeights(point,out int first,out _,out _);
            return zoneBiomes[first];
        }

        // Atmosphere for each patch in the patch's own biome.
        void DressRoomPatches(int room)
        {
            for(int i=0;i<zonePatches.Count;i++)
            {
                if(zonePatches[i].room!=room) continue;
                var saved=biome;biome=zoneBiomes[zonePatches[i].zone];
                Vector3 p=PatchPoint(i);
                BiomeAtmosphere.Create(generated,new[]{p},biome.Id,false);
                AccentLight(p+Vector3.up*2.2f,Color.Lerp(biome.Accent,new Color(1,.85f,.7f),.4f),11,.55f);
                biome=saved;
            }
        }
    }
}
