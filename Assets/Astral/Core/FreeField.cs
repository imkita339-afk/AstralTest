using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    [Serializable]
    public sealed class PlanetSpec
    {
        public int GravisRequired=2,TotalRequired=3,Spears=10;
        public int LuxRequired,ResonRequired,TotumRequired;
        public bool DistinctAttributes;
        public float AreaExpansion;
        public float GravisDamage,LuxDamage;
        public float Delay=1,AreaRadius=3f,Damage=20,Slow=.2f,SlowDuration=1.5f;

        internal int Required(AttributeKind attribute) => attribute switch
        {
            AttributeKind.Gravis => GravisRequired, AttributeKind.Lux => LuxRequired,
            AttributeKind.Reson => ResonRequired, AttributeKind.Totum => TotumRequired, _ => 0
        };
    }

    public readonly struct StarContribution
    {
        public readonly int PlanetLinks,StrongestNeighborRank;
        public readonly bool GeminiProtected;
        public readonly double RetainedFraction,Points;
        public bool Connected => PlanetLinks>0 || StrongestNeighborRank>0;

        internal StarContribution(ItemSpec star,int planetLinks,int neighborRank,bool geminiProtected)
        {
            PlanetLinks=planetLinks;StrongestNeighborRank=neighborRank;GeminiProtected=geminiProtected;
            RetainedFraction=geminiProtected ? 1 : Math.Pow(StarProgression.RetainedPercentPerPlanet(neighborRank)/100.0,planetLinks);
            Points=Math.Max(0,star.Power)*RetainedFraction;
        }
    }

    // Deterministic soft-disc solver in a square, shared by server, preview, workbench and tests.
    // The dragged object is kinematic; all other discs move according to inverse area (mass).
    public static class FreeField
    {
        public const float ContactTolerance=.024f,SoftCompression=.12f,BoundaryCompression=.1f,BondReleaseGap=.12f;
        public const float PlanetRepulsionScale=1.10f,MoveStep=.02f,MaxCoordinate=4;
        // Base square area of the field (capacity). 1.4 = forty percent more room than the original unit square.
        public const float BaseArea=1.4f;
        public static float BaseHalfSize => (float)Math.Sqrt(BaseArea);
        const float EdgeStiffness=.42f,HeldEdgeTravel=.28f;
        public static List<InventoryItem> Clone(IReadOnlyList<InventoryItem> inventory) => inventory.Select(i=>i.Clone()).ToList();
        public static float HalfSize(IEnumerable<InventoryItem> inventory)
        {
            float area=BaseArea;
            bool anchored=false;
            foreach(var item in inventory)
            {
                if(!item.OnField || item.Spec==null) continue;
                area+=Math.Max(0,item.Spec.FieldExpansion);
                anchored|=item.IsPlanet && !item.Detached && item.Spec.Planet?.AreaExpansion>0 && Inside(item,1);
            }
            if(!anchored) return (float)Math.Sqrt(area);
            var active=FieldItems(inventory);
            var planets=active.Where(i=>i.IsPlanet).ToArray();
            var links=new List<StarLink>();
            Connect(active.Where(i=>!i.IsPlanet).ToArray(),planets,links);
            var items=active.ToDictionary(i=>i.InstanceId);
            foreach(var planet in planets)
                if(planet.Spec.Planet?.AreaExpansion>0 && FindRecipe(planet,links,items)!=null) area+=planet.Spec.Planet.AreaExpansion;
            return (float)Math.Sqrt(area);
        }
        public static bool Inside(InventoryItem item,float halfSize)
            => Math.Max(Math.Abs(item.X),Math.Abs(item.Y))+item.Radius*(1-BoundaryCompression)<=halfSize+.0005f;
        public static bool Move(IList<InventoryItem> inventory,int id,float x,float y,bool onField)
        {
            if(!float.IsFinite(x) || !float.IsFinite(y) || Math.Abs(x)>MaxCoordinate || Math.Abs(y)>MaxCoordinate) return false;
            var held=inventory.FirstOrDefault(i=>i.InstanceId==id);if(held==null) return false;
            var bonds=Evaluate(inventory.ToArray()).Links;
            var connected=new HashSet<int>{id};
            for(int pass=0;pass<inventory.Count;pass++)
            {
                int count=connected.Count;
                foreach(var bond in bonds)
                    if(connected.Contains(bond.A) || connected.Contains(bond.B)) { connected.Add(bond.A);connected.Add(bond.B); }
                if(count==connected.Count) break;
            }
            float fromX=held.X,fromY=held.Y;
            bool wasOnField=held.OnField;held.OnField=onField;
            if(!onField) { held.Detached=false;SettleOverflow(inventory);RememberLinks(inventory);return true; }
            if(!wasOnField) { fromX=x;fromY=y;held.X=x;held.Y=y; }
            float dx=x-fromX,dy=y-fromY;
            int steps=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(dx*dx+dy*dy)/MoveStep));
            var ordered=inventory.Where(i=>i.OnField).OrderBy(i=>i.InstanceId).ToArray();
            for(int step=1;step<=steps && held.OnField;step++)
            {
                float nextX=fromX+dx*step/steps,nextY=fromY+dy*step/steps;
                // A finite spring, not a clamp: enough directed travel still crosses the
                // compressed boundary. Repeated stationary commands do not add pressure.
                if(!wasOnField || Math.Abs(dx)+Math.Abs(dy)>.000001f)
                {
                    float half=HalfSize(inventory);
                    nextX=ResistHeldEdge(nextX,half-held.Radius);
                    nextY=ResistHeldEdge(nextY,half-held.Radius);
                }
                float tx=nextX-held.X,ty=nextY-held.Y;
                // A held linked group follows the drag softly. Springs restore its contacts;
                // obstacles, excessive stretch and the field edge can still break the group.
                foreach(var item in ordered)
                    if(item!=held && item.OnField && connected.Contains(item.InstanceId)) { item.X+=tx*.72f;item.Y+=ty*.72f; }
                held.X=nextX;held.Y=nextY;
                for(int pass=0;pass<48;pass++)
                {
                    float deepest=ResolveContacts(ordered,held);
                    float bondError=0;
                    foreach(var bond in bonds)
                    {
                        var u=ordered.FirstOrDefault(i=>i.InstanceId==bond.A);var v=ordered.FirstOrDefault(i=>i.InstanceId==bond.B);
                        if(u==null || v==null || !u.OnField || !v.OnField) continue;
                        float d=Distance(u,v),rest=(u.Radius+v.Radius)*.97f;
                        if(d<=rest+.001f || d>u.Radius+v.Radius+.18f) continue;
                        float error=d-rest;bondError=Math.Max(bondError,error);
                        float iu=u==held ? 0 : 1/(u.Radius*u.Radius),iv=v==held ? 0 : 1/(v.Radius*v.Radius),sum=iu+iv;
                        if(sum<=0 || d<.0001f) continue;
                        float bx=(v.X-u.X)/d*error*.3f,by=(v.Y-u.Y)/d*error*.3f;
                        u.X+=bx*iu/sum;u.Y+=by*iu/sum;v.X-=bx*iv/sum;v.Y-=by*iv/sum;
                    }
                    ResolveEdges(ordered,held,HalfSize(inventory));
                    SettleOverflow(inventory);
                    if(deepest<.0002f && bondError<.001f) break;
                }
            }
            // Collision constraints win over springs in a crowded connected cluster.
            for(int pass=0;pass<128;pass++)
            {
                float overlap=ResolveContacts(ordered,held);SettleOverflow(inventory);
                if(overlap<.0002f) break;
            }
            SettleOverflow(inventory);RememberLinks(inventory);return true;
        }
        static float ResistHeldEdge(float target,float limit)
        {
            float beyond=Math.Abs(target)-Math.Max(0,limit);
            return beyond<=0 ? target : Math.Sign(target)*(Math.Max(0,limit)+beyond*HeldEdgeTravel);
        }
        static void ResolveEdges(InventoryItem[] ordered,InventoryItem held,float half)
        {
            foreach(var item in ordered)
            {
                if(!item.OnField || item==held) continue;
                float limit=Math.Max(0,half-item.Radius);
                float x=Math.Max(0,Math.Abs(item.X)-limit),y=Math.Max(0,Math.Abs(item.Y)-limit);
                item.X-=Math.Sign(item.X)*x*EdgeStiffness;
                item.Y-=Math.Sign(item.Y)*y*EdgeStiffness;
            }
        }
        static float ResolveContacts(InventoryItem[] ordered,InventoryItem held)
        {
            float deepest=0;
            for(int a=0;a<ordered.Length;a++) for(int b=a+1;b<ordered.Length;b++)
            {
                var u=ordered[a];var v=ordered[b];if(!u.OnField || !v.OnField) continue;
                float x=v.X-u.X,y=v.Y-u.Y,d=(float)Math.Sqrt(x*x+y*y);
                float rest=u.Radius+v.Radius;
                float overlap=rest*(1-SoftCompression)-d;
                // This halo is exclusively planet-planet. It never participates in
                // graph contacts, activation, ports, fusion, area or star feeding.
                float halo=u.IsPlanet && v.IsPlanet ? Math.Max(0,rest*PlanetRepulsionScale-d) : 0;
                if(overlap<=.0001f && halo<=.0001f) continue;
                deepest=Math.Max(deepest,Math.Max(overlap,halo*.25f));
                if(d<.00001f) { double angle=((u.InstanceId*31L+v.InstanceId*17L)%360)*Math.PI/180;x=(float)Math.Cos(angle);y=(float)Math.Sin(angle);d=1; }
                float iu=u==held ? 0 : 1/(u.Radius*u.Radius),iv=v==held ? 0 : 1/(v.Radius*v.Radius),sum=iu+iv;
                if(sum<=0) continue;
                float correction=Math.Max(Math.Max(0,overlap)*.42f,halo*.12f)+.000002f;x/=d;y/=d;
                u.X-=x*correction*iu/sum;u.Y-=y*correction*iu/sum;
                v.X+=x*correction*iv/sum;v.Y+=y*correction*iv/sum;
            }
            return deepest;
        }
        public static void RememberLinks(IList<InventoryItem> inventory)
        {
            var graph=Evaluate(inventory.ToArray());
            foreach(var item in inventory)
            {
                item.BoundPlanets.Clear();
                if(item.OnField && !item.IsPlanet) item.BoundItems.AddRange(graph.Links.Where(l=>l.A==item.InstanceId || l.B==item.InstanceId).Select(l=>l.A==item.InstanceId ? l.B : l.A));
            }
        }
        public static bool Detach(IList<InventoryItem> inventory,int id)
        {
            var item=inventory.FirstOrDefault(i=>i.InstanceId==id);if(item==null) return false;
            item.Detached=true;item.BoundItems.Clear();
            foreach(var other in inventory) other.BoundItems.Remove(id);
            return true;
        }
        public static void SettleOverflow(IList<InventoryItem> inventory)
        {
            // Removing Spatium can shrink the square repeatedly. Only removals occur here,
            // so the cascade always terminates and stored objects never rescue themselves.
            for(int pass=0;pass<=inventory.Count;pass++)
            {
                float half=HalfSize(inventory);bool changed=false;
                foreach(var item in inventory)
                    if(item.OnField && !Inside(item,half)) { item.OnField=false;changed=true; }
                if(!changed) return;
            }
        }
        public static GraphResult Evaluate(IReadOnlyList<InventoryItem> inventory,GraphResult previous=null)
        {
            var result=new GraphResult();
            var active=FieldItems(inventory);
            var planets=active.Where(i=>i.IsPlanet).ToArray();
            var stars=active.Where(i=>!i.IsPlanet).ToArray();
            var items=active.ToDictionary(i=>i.InstanceId);
            Connect(stars,planets,result.Links);
            var directPlanetLinks=result.Links.Where(link=>items[link.B].IsPlanet).ToLookup(link=>link.A);
            var neighborRanks=new Dictionary<int,int>();
            foreach(var link in result.Links)
            {
                if(items[link.B].IsPlanet) continue;
                RecordNeighbor(link.A,items[link.B]);RecordNeighbor(link.B,items[link.A]);
            }
            void RecordNeighbor(int star,InventoryItem neighbor)
            {
                neighborRanks.TryGetValue(star,out int previousRank);
                int rank=StarProgression.Rank(neighbor.Spec);
                neighborRanks[star]=Math.Max(previousRank,rank);
            }
            float area=BaseArea+active.Sum(item=>Math.Max(0,item.Spec.FieldExpansion));
            foreach(var planet in planets)
            {
                result.PlanetCharges[planet.InstanceId]=result.Links.Count(link=>link.B==planet.InstanceId);
                var recipe=FindRecipe(planet,result.Links,items);
                if(recipe==null && planet.Spec.FieldExpansion<=0) continue;
                result.PlanetRecipes.Add(planet.InstanceId,recipe ?? Array.Empty<int>());
                area+=planet.Spec.Planet?.AreaExpansion ?? 0;
            }
            PlanetRules.ResolveNeighbors(planets,items,result);
            var unpenalized=new HashSet<int>();
            foreach(var entry in result.PlanetPairs)
            {
                if(PlanetRules.Kind(items[entry.Key].Spec.Id)!=PlanetKind.Gemini) continue;
                var pair=entry.Value;
                if(directPlanetLinks[pair.FirstStar].Count()==2) unpenalized.Add(pair.FirstStar);
                if(directPlanetLinks[pair.SecondStar].Count()==2) unpenalized.Add(pair.SecondStar);
            }
            foreach(var star in stars)
            {
                neighborRanks.TryGetValue(star.InstanceId,out int neighborRank);
                var contribution=new StarContribution(star.Spec,directPlanetLinks[star.InstanceId].Count(),neighborRank,unpenalized.Contains(star.InstanceId));
                result.StarContributions.Add(star.InstanceId,contribution);
                result.Attributes[(int)star.Spec.Attribute]+=(float)contribution.Points;
            }
            result.FieldHalfSize=(float)Math.Sqrt(area);result.SpaceBonus=area-BaseArea;
            foreach(var item in active) result.Fill+=(float)Math.PI*item.Radius*item.Radius;
            result.Fill=Math.Min(1,result.Fill/(4*area));
            return result;
        }

        static InventoryItem[] FieldItems(IEnumerable<InventoryItem> inventory)
            => inventory.Where(i=>i.OnField && i.Spec!=null).OrderBy(i=>i.InstanceId).ToArray();

        static int[] FindRecipe(InventoryItem planet, List<StarLink> links, Dictionary<int,InventoryItem> items)
        {
            if(planet.Detached) return null;
            bool anchored=planet.Spec.Planet?.AreaExpansion>0;
            if(anchored && !Inside(planet,1)) return null;
            return PlanetRules.Recipe(planet,links.Where(link=>link.B==planet.InstanceId)
                .Select(link=>items[link.A]).Where(star=>!anchored || Inside(star,1)));
        }

        static void Connect(InventoryItem[] starsOnField,InventoryItem[] planets,List<StarLink> links)
        {
            var candidates=new List<(InventoryItem A,InventoryItem B,float Distance,bool Retained)>();
            foreach(var star in starsOnField)
            {
                foreach(var planet in planets) AddCandidate(star,planet);
            }
            for(int a=0;a<starsOnField.Length;a++) for(int b=a+1;b<starsOnField.Length;b++) AddCandidate(starsOnField[a],starsOnField[b]);
            void AddCandidate(InventoryItem a,InventoryItem b)
            {
                if(a.Detached || b.Detached || a.Spec.FieldExpansion>0 || b.Spec.FieldExpansion>0) return;
                bool retained=a.BoundItems.Contains(b.InstanceId) || b.BoundItems.Contains(a.InstanceId);
                float distance=Distance(a,b);
                if(distance<=a.Radius+b.Radius+(retained ? BondReleaseGap : ContactTolerance)) candidates.Add((a,b,distance,retained));
            }
            var used=starsOnField.ToDictionary(i=>i.InstanceId,_=>0);
            foreach(var edge in candidates.OrderByDescending(c=>c.Retained).ThenBy(c=>c.B.IsPlanet ? 0 : 1).ThenBy(c=>c.Distance).ThenBy(c=>c.A.InstanceId).ThenBy(c=>c.B.InstanceId))
            {
                if(used[edge.A.InstanceId]>=Math.Max(0,edge.A.Spec.Ports)) continue;
                if(!edge.B.IsPlanet && used[edge.B.InstanceId]>=Math.Max(0,edge.B.Spec.Ports)) continue;
                used[edge.A.InstanceId]++;if(!edge.B.IsPlanet) used[edge.B.InstanceId]++;
                links.Add(new StarLink(edge.A.InstanceId,edge.B.InstanceId,1));
            }
        }
        public static float Distance(InventoryItem a,InventoryItem b)
        { float x=a.X-b.X,y=a.Y-b.Y;return (float)Math.Sqrt(x*x+y*y); }
    }
}
