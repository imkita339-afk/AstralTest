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

        public bool TryGetOther(int planet,out int other)
        {
            other=planet==First ? Second : First;
            return First!=Second && (planet==First || planet==Second);
        }
    }

    public static class PlanetRules
    {
        public static PlanetKind Kind(string id) =>
            Enum.TryParse<PlanetKind>(id,true,out var kind) ? kind : PlanetKind.None;

        static bool SingleNeighbor(PlanetKind kind) => kind is PlanetKind.Anulus or PlanetKind.Lentis or
            PlanetKind.Velaria or PlanetKind.Siphon or PlanetKind.Limen or PlanetKind.Nivalis or PlanetKind.Aequor or PlanetKind.Celeria;

        public static bool NeedsNeighbors(PlanetKind kind) => SingleNeighbor(kind) ||
            kind is PlanetKind.Trinus or PlanetKind.Pons or PlanetKind.Gemini;

        static bool HasInterval(InventoryItem item) => Kind(item.Spec.Id) is PlanetKind.Earth or PlanetKind.Moon or
            PlanetKind.Venus or PlanetKind.Phobos or PlanetKind.Janssen or PlanetKind.Velum or PlanetKind.Catena or PlanetKind.Accretio;

        static bool AcceptsNeighbor(PlanetKind source,InventoryItem target)
        {
            var kind=Kind(target.Spec.Id);
            return source switch
            {
                PlanetKind.Anulus or PlanetKind.Limen or PlanetKind.Aequor =>
                    kind is PlanetKind.Venus or PlanetKind.Moon or PlanetKind.Pluto or PlanetKind.Janssen,
                PlanetKind.Lentis => kind is PlanetKind.Earth or PlanetKind.Velum,
                PlanetKind.Celeria => kind is PlanetKind.Earth or PlanetKind.Velum or PlanetKind.Neptune,
                PlanetKind.Nivalis => kind is PlanetKind.Moon or PlanetKind.Mars or PlanetKind.Tylos,
                PlanetKind.Velaria or PlanetKind.Siphon => HasNativeHit(kind) && target.Spec.Planet is { } effect &&
                    (effect.GravisDamage>0 || effect.LuxDamage>0),
                _ => false
            };
        }

        public static bool HasNativeHit(PlanetKind kind) => kind is not (PlanetKind.None or PlanetKind.Gemini or
            PlanetKind.Poltergeist or PlanetKind.Lentis or PlanetKind.Limen);

        // FieldItems supplies ascending instance IDs. Ties in distance, bridges and duplicate
        // modifiers therefore have the same winners on the server, in a preview and after a snapshot.
        internal static void ResolveNeighbors(InventoryItem[] planets,Dictionary<int,InventoryItem> items,GraphResult graph)
        {
            if(graph.PlanetRecipes.Count==0) return;
            var powered=planets.Where(p=>graph.PlanetRecipes.ContainsKey(p.InstanceId)).ToArray();
            var bridges=powered.Where(p=>Kind(p.Spec.Id)==PlanetKind.Pons).ToArray();
            var usedBridges=new HashSet<int>();
            var receivers=new HashSet<(PlanetKind,int)>();
            foreach(var source in powered)
            {
                int id=source.InstanceId;
                var kind=Kind(source.Spec.Id);
                if(kind==PlanetKind.Pons) continue;
                if(kind is PlanetKind.Gemini or PlanetKind.Trinus)
                {
                    bool gemini=kind==PlanetKind.Gemini;
                    if(!TryPair(source,powered,graph,items,gemini ? _=>true : HasInterval,gemini,out var pair)) continue;
                    graph.PlanetPairs.Add(id,pair);
                }
                else if(SingleNeighbor(kind))
                {
                    InventoryItem selected=null,selectedBridge=null;
                    float nearest=float.PositiveInfinity;
                    foreach(var target in powered)
                    {
                        if(target==source || !AcceptsNeighbor(kind,target)) continue;
                        float distance=FreeField.Distance(source,target);
                        if(distance>=nearest || !TryRoute(graph.PlanetRecipes[id],graph.PlanetRecipes[target.InstanceId],
                            bridges,graph,out var bridge)) continue;
                        selected=target;selectedBridge=bridge;nearest=distance;
                    }
                    if(selected==null || !receivers.Add((kind,selected.InstanceId))) continue;
                    graph.PlanetNeighbors.Add(id,selected.InstanceId);
                    if(selectedBridge!=null) usedBridges.Add(selectedBridge.InstanceId);
                }
                graph.ActivePlanets.Add(id);
            }
            if(usedBridges.Count>0)
            {
                graph.ActivePlanets.AddRange(usedBridges);
                graph.ActivePlanets.Sort();
            }
        }

        static bool TryRoute(int[] own,int[] theirs,InventoryItem[] bridges,GraphResult graph,out InventoryItem bridge)
        {
            bridge=null;
            foreach(int star in own) if(Array.IndexOf(theirs,star)>=0) return true;
            foreach(var candidate in bridges)
            {
                var via=graph.PlanetRecipes[candidate.InstanceId];
                if(via.Length!=2) continue;
                if(Array.IndexOf(own,via[0])>=0 && Array.IndexOf(theirs,via[1])>=0 ||
                    Array.IndexOf(own,via[1])>=0 && Array.IndexOf(theirs,via[0])>=0)
                { bridge=candidate;return true; }
            }
            return false;
        }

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
