using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    public enum PlanetKind : byte
    {
        None, Mercury, Venus, Earth, Moon, Mars, Phobos, Neptune, Pluto, Spatium,
        Ferrum, Gemini, Cauda, Periastron, Velum, Poltergeist, Nucleus, Accretio,
        Vitrum, Janssen, Umbra, Scissio, Tylos, Nimbus, Catena, Coniunctio, Obliqua,
        Turbo, Exilium, Sulfur, Methuselah, Magnes, Nix, Infra,
        Anulus, Lentis, Trinus, Pons, Velaria, Siphon, Limen, Nivalis, Aequor, Celeria
    }

    public readonly struct PlanetPair
    {
        public readonly int First, Second, FirstStar, SecondStar;

        public PlanetPair(int first, int second, int firstStar, int secondStar)
        {
            First=first;Second=second;FirstStar=firstStar;SecondStar=secondStar;
        }

        public int Other(int planet) => planet==First ? Second : planet==Second ? First : 0;
    }

    public static class PlanetRules
    {
        public static PlanetKind Kind(string id) =>
            Enum.TryParse<PlanetKind>(id,true,out var kind) ? kind : PlanetKind.None;

        internal static int[] Recipe(InventoryItem planet, IEnumerable<InventoryItem> contacts)
        {
            var spec=planet.Spec.Planet;
            if(spec==null) return null;
            var links=contacts.OrderBy(star=>FreeField.Distance(planet,star)).ThenBy(star=>star.InstanceId).ToArray();
            if(links.Length<spec.TotalRequired) return null;
            var selected=new List<InventoryItem>(spec.TotalRequired);
            for(int attribute=0;attribute<4;attribute++)
            {
                int wanted=spec.Required((AttributeKind)attribute);
                foreach(var star in links)
                {
                    if(wanted==0) break;
                    if(star.Spec.Attribute!=(AttributeKind)attribute) continue;
                    selected.Add(star);wanted--;
                }
                if(wanted>0) return null;
            }
            foreach(var star in links)
            {
                if(selected.Count>=spec.TotalRequired) break;
                if(selected.Contains(star) || spec.DistinctAttributes && selected.Any(existing=>existing.Spec.Attribute==star.Spec.Attribute)) continue;
                selected.Add(star);
            }
            return selected.Count==spec.TotalRequired ? selected.Select(star=>star.InstanceId).ToArray() : null;
        }

        public static bool TryPair(InventoryItem center, IReadOnlyList<InventoryItem> planets, GraphResult graph,
            IReadOnlyDictionary<int,InventoryItem> items, Predicate<InventoryItem> accepts, bool gemini, out PlanetPair pair)
        {
            pair=default;
            if(!graph.PlanetRecipes.TryGetValue(center.InstanceId,out var own)) return false;
            float best=float.PositiveInfinity;
            foreach(var first in planets)
            {
                if(first==center || !graph.PlanetRecipes.TryGetValue(first.InstanceId,out var left) || !accepts(first)) continue;
                foreach(var second in planets)
                {
                    if(second==center || second==first || !graph.PlanetRecipes.TryGetValue(second.InstanceId,out var right) || !accepts(second)) continue;
                    float distance=FreeField.Distance(center,first)+FreeField.Distance(center,second);
                    if(distance>=best) continue;
                    foreach(int l in own)
                    {
                        if(Array.IndexOf(left,l)<0 || gemini && items[l].Spec.Attribute!=AttributeKind.Gravis) continue;
                        foreach(int r in own)
                        {
                            if(r==l || Array.IndexOf(right,r)<0 || gemini && items[r].Spec.Attribute!=AttributeKind.Lux) continue;
                            pair=new PlanetPair(first.InstanceId,second.InstanceId,l,r);
                            best=distance;break;
                        }
                        if(distance==best) break;
                    }
                }
            }
            return !float.IsPositiveInfinity(best);
        }
    }
}
