using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    [Flags]
    public enum Affinity { None = 0, Melee = 1, Ranged = 2, Astral = 4, Summon = 8, Nebula = 16 }
    public enum ItemKind { Star, Planet }
    public enum AttributeKind { Gravis, Lux, Reson, Totum }
    public enum WeaponForm { Core, Heavy, Twin, Emitter, Aegis, Sword, Imprint, Firearm, Bow }
    public enum WeaponTechnique { Strike=0, Focus=1, Decay=2 }

    [Serializable]
    public sealed class ItemSpec
    {
        public string Id = "star", Name = "Star";
        public AttributeKind Attribute;
        public ItemKind Kind;
        public int Rarity=1;
        public float Radius=.18f;
        public float FieldExpansion;
        public PlanetSpec Planet=new PlanetSpec();
        public Affinity Affinities = Affinity.Melee;
        public int Ports = 2;
        public float Reach = 1.5f, Power = 8, SupportPower = .18f;
        public bool IsSupport;
    }

    [Serializable]
    public struct Cell : IEquatable<Cell>
    {
        public int X, Y;
        public Cell(int x, int y) { X = x; Y = y; }
        public bool Equals(Cell other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is Cell c && Equals(c);
        public override int GetHashCode() => X * 397 ^ Y;
        public static float Distance(Cell a, Cell b)
        { int x = a.X - b.X, y = a.Y - b.Y; return (float)Math.Sqrt(x * x + y * y); }
    }

    [Serializable]
    public sealed class InventoryItem
    {
        public int InstanceId;
        public ItemSpec Spec;
        public Cell Cell;
        public float X,Y;
        public bool OnField;
        public bool Detached;
        public List<int> BoundPlanets=new List<int>();
        // Keep the serialized legacy name; peers may now be either stars or planets.
        public List<int> BoundItems => BoundPlanets;
        public bool Equipped => OnField;
        public bool IsPlanet => Spec.Kind==ItemKind.Planet;
        public float Radius => Spec.Radius>0 ? Spec.Radius : IsPlanet ? .324f : .18f;
        public InventoryItem Clone() => new InventoryItem(InstanceId,Spec,Cell){X=X,Y=Y,OnField=OnField,Detached=Detached,BoundPlanets=new List<int>(BoundPlanets)};
        public InventoryItem(int id, ItemSpec spec, Cell cell) { InstanceId = id; Spec = spec; Cell = cell; OnField=cell.X>=0 && cell.Y>=0; X=(cell.X-3)*.38f;Y=(cell.Y-3)*.38f; }
    }

    public sealed class StarLink
    {
        public int A, B;
        public float Efficiency;
        public StarLink(int a, int b, float efficiency) { A = a; B = b; Efficiency = efficiency; }
        public bool Joins(int a, int b) => (A == a && B == b) || (A == b && B == a);
    }

    [Serializable]
    public sealed class ConstellationSpec
    {
        public string Id = "comet", Name = "Comet";
        public Cell[] Shape = { new Cell(0, 0), new Cell(1, 0), new Cell(2, 0) };
        public Affinity RequiredAffinity = Affinity.Melee;
        public AttributeKind BonusAttribute;
        public float Bonus = 10;
    }

    public sealed class GraphResult
    {
        public readonly Dictionary<int,int[]> PlanetRecipes=new Dictionary<int,int[]>();
        // Recipes describe power. A neighbour ability becomes active only when it has a usable route.
        public readonly Dictionary<int,PlanetPair> PlanetPairs=new Dictionary<int,PlanetPair>();
        public readonly Dictionary<int,int> PlanetNeighbors=new Dictionary<int,int>();
        public readonly List<StarLink> Links = new List<StarLink>();
        public readonly List<string> Harmonies = new List<string>();
        public readonly float[] Attributes = new float[4];
        public readonly Dictionary<int,StarContribution> StarContributions=new Dictionary<int,StarContribution>();
        public readonly List<int> ActivePlanets=new List<int>();
        public readonly Dictionary<int,int> PlanetCharges=new Dictionary<int,int>();
        public float Fill;
        public float FieldHalfSize=1.18321596f,SpaceBonus;
        public float this[AttributeKind kind] => Attributes[(int)kind];
    }

    public static class StarGraph
    {
        public const int BoardSize = 7, InventoryLimit = 16;
        public static bool CanPlace(IReadOnlyList<InventoryItem> stars, int id, Cell cell)
        {
            if (cell.X == -1 && cell.Y == -1) return true;
            return cell.X >= 0 && cell.Y >= 0 && cell.X < BoardSize && cell.Y < BoardSize &&
                   !stars.Any(s => s.InstanceId != id && s.Equipped && s.Cell.Equals(cell));
        }

        public static bool Compatible(ItemSpec a, ItemSpec b) => a != null && b != null &&
            !(a.IsSupport && b.IsSupport) && (a.Affinities & b.Affinities) != 0;

        // Shortest eligible links win. Instance IDs break ties, independent of inventory order.
        public static GraphResult Evaluate(IReadOnlyList<InventoryItem> inventory, IReadOnlyList<ConstellationSpec> patterns)
        {
            var result = new GraphResult();
            var stars = inventory.Where(s => s.Equipped && s.Spec != null).OrderBy(s => s.InstanceId).ToArray();
            var candidates = new List<StarLink>();
            for (int a = 0; a < stars.Length; a++)
            for (int b = a + 1; b < stars.Length; b++)
            {
                var x = stars[a]; var y = stars[b];
                float d = Cell.Distance(x.Cell, y.Cell), reach = Math.Min(x.Spec.Reach, y.Spec.Reach);
                if (!Compatible(x.Spec, y.Spec) || d < .001f || d > reach || reach <= 0) continue;
                // Adjacent cells: 100%. At maximum reach: 60%. Never rewards zero-distance stacking.
                float q = 1 - .4f * Math.Max(0, d - 1) / Math.Max(.001f, reach - 1);
                candidates.Add(new StarLink(x.InstanceId, y.InstanceId, q));
            }
            var used = stars.ToDictionary(s => s.InstanceId, s => 0);
            var byId = stars.ToDictionary(s => s.InstanceId);
            candidates.Sort((a,b) => {
                int c = Cell.Distance(byId[a.A].Cell, byId[a.B].Cell).CompareTo(Cell.Distance(byId[b.A].Cell, byId[b.B].Cell));
                if (c != 0) return c; c = a.A.CompareTo(b.A); return c != 0 ? c : a.B.CompareTo(b.B);
            });
            foreach (var link in candidates)
            {
                if (used[link.A] >= Math.Max(0, byId[link.A].Spec.Ports) || used[link.B] >= Math.Max(0, byId[link.B].Spec.Ports)) continue;
                used[link.A]++; used[link.B]++; result.Links.Add(link);
            }
            foreach (var star in stars)
            {
                if (star.Spec.IsSupport) continue;
                float links = 0, supports = 0;
                foreach (var link in result.Links)
                {
                    if (link.A != star.InstanceId && link.B != star.InstanceId) continue;
                    var other = byId[link.A == star.InstanceId ? link.B : link.A];
                    if (other.Spec.IsSupport) supports += Math.Max(0, other.Spec.SupportPower) * link.Efficiency;
                    else links += .12f * link.Efficiency;
                }
                // Support amplification is additive and capped: no recursive amplifier loops.
                result.Attributes[(int)star.Spec.Attribute] += Math.Max(0, star.Spec.Power) * (1 + Math.Min(.48f, links) + Math.Min(.6f, supports));
            }
            if (patterns != null) foreach (var pattern in patterns)
            {
                if (pattern.Shape == null || pattern.Shape.Length < 2) continue;
                if (!Matches(stars, result.Links, pattern)) continue;
                result.Harmonies.Add(pattern.Id);
                result.Attributes[(int)pattern.BonusAttribute] += Math.Max(0, pattern.Bonus);
            }
            return result;
        }

        static bool Matches(InventoryItem[] stars, List<StarLink> links, ConstellationSpec pattern)
        {
            var eligible = stars.Where(s => !s.Spec.IsSupport && (s.Spec.Affinities & pattern.RequiredAffinity) != 0).ToArray();
            foreach (var anchor in eligible)
            for (int mirror = 0; mirror < 2; mirror++)
            for (int turn = 0; turn < 4; turn++)
            {
                var matches = new List<InventoryItem>();
                Cell first = Transform(pattern.Shape[0], mirror, turn);
                foreach (var point in pattern.Shape)
                {
                    Cell q = Transform(point, mirror, turn);
                    var found = eligible.FirstOrDefault(s => s.Cell.Equals(new Cell(anchor.Cell.X + q.X - first.X, anchor.Cell.Y + q.Y - first.Y)));
                    if (found == null) break;
                    matches.Add(found);
                }
                if (matches.Count != pattern.Shape.Length || matches.Select(s=>s.InstanceId).Distinct().Count() != matches.Count) continue;
                // The shape must be connected through actual allocated links, not proximity alone.
                var visited = new HashSet<int> { matches[0].InstanceId };
                for (int pass = 0; pass < matches.Count; pass++)
                foreach (var a in matches) foreach (var b in matches)
                    if (visited.Contains(a.InstanceId) && links.Any(l => l.Joins(a.InstanceId, b.InstanceId))) visited.Add(b.InstanceId);
                if (visited.Count == matches.Count) return true;
            }
            return false;
        }

        static Cell Transform(Cell c, int mirror, int turn)
        {
            int x = mirror == 0 ? c.X : -c.X, y = c.Y;
            for (int i=0; i<turn; i++) { int old=x; x=-y; y=old; }
            return new Cell(x,y);
        }
    }
}
