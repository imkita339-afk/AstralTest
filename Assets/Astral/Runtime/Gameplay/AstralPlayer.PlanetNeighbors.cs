using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        readonly struct NativePlanetHit
        {
            public readonly int Item;
            public readonly AstralEnemy Enemy;
            public readonly ulong Target;
            public readonly Vector3 Point;
            public readonly bool Projectile;
            public readonly BattleArea Area;

            public NativePlanetHit(int item,AstralEnemy enemy,ulong target,Vector3 point,bool projectile,BattleArea area)
            { Item=item;Enemy=enemy;Target=target;Point=point;Projectile=projectile;Area=area; }
        }

        readonly List<NativePlanetHit> nativePlanetHits=new List<NativePlanetHit>();
        readonly Dictionary<(PlanetKind Kind,int Receiver),BattlePlanet> planetEnhancers=new Dictionary<(PlanetKind,int),BattlePlanet>();
        int methuselahFloor=-1,methuselahItem,methuselahStar,methuselahFeeder;
        bool methuselahBossSeen;

        void RebuildPlanetNeighbors()
        {
            planetEnhancers.Clear();
            if(activeBattlePlanets.Count==0) return;
            var items=Inventory.Where(item=>item.OnField).ToDictionary(item=>item.InstanceId);
            var planets=activeBattlePlanets.Select(state=>state.Item).ToArray();
            foreach(var source in activeBattlePlanets)
            {
                source.Neighbor=0;source.Pair=default;
                int id=source.Item.InstanceId;
                if(source.Kind==PlanetKind.Gemini) Build.GeminiPairs.TryGetValue(id,out source.Pair);
                else if(source.Kind==PlanetKind.Trinus)
                    PlanetRules.TryPair(source.Item,planets,Build,items,item=>HasInterval(PlanetRules.Kind(item.Spec.Id)),false,out source.Pair);
                else if(source.Kind==PlanetKind.Catena) source.ChainLength=PlanetChainLength(id,items);
                if(!IsSingleNeighborPlanet(source.Kind)) continue;
                float distance=float.PositiveInfinity;
                foreach(var other in activeBattlePlanets)
                {
                    if(other==source || !AcceptsNeighbor(source.Kind,other) || !EitherNeighbor(source,other)) continue;
                    float near=FreeField.Distance(source.Item,other.Item);
                    if(near>distance || near==distance && other.Item.InstanceId>=source.Neighbor) continue;
                    distance=near;source.Neighbor=other.Item.InstanceId;
                }
                if(source.Neighbor==0) continue;
                var key=(source.Kind,source.Neighbor);
                // Every copy of a modifier uses the same hero's attributes. Use the first
                // available source for proc modifiers without multiplying an area's radius.
                if(!planetEnhancers.TryGetValue(key,out var current) || source.Item.InstanceId<current.Item.InstanceId)
                    planetEnhancers[key]=source;
            }
        }

        bool EitherNeighbor(BattlePlanet source,BattlePlanet other)
        {
            if(!Build.PlanetRecipes.TryGetValue(source.Item.InstanceId,out var own) ||
                !Build.PlanetRecipes.TryGetValue(other.Item.InstanceId,out var theirs)) return false;
            if(SharePlanetStar(own,theirs)) return true;
            foreach(var bridge in activeBattlePlanets)
            {
                if(bridge.Kind!=PlanetKind.Pons || bridge==source || bridge==other ||
                    !Build.PlanetRecipes.TryGetValue(bridge.Item.InstanceId,out var stars) || stars.Length!=2) continue;
                if(Array.IndexOf(own,stars[0])>=0 && Array.IndexOf(theirs,stars[1])>=0 ||
                    Array.IndexOf(own,stars[1])>=0 && Array.IndexOf(theirs,stars[0])>=0) return true;
            }
            return false;
        }

        static bool SharePlanetStar(int[] a,int[] b)
        {
            foreach(int id in a) if(Array.IndexOf(b,id)>=0) return true;
            return false;
        }

        static bool IsSingleNeighborPlanet(PlanetKind kind) => kind==PlanetKind.Anulus || kind==PlanetKind.Lentis ||
            kind==PlanetKind.Velaria || kind==PlanetKind.Siphon || kind==PlanetKind.Limen ||
            kind==PlanetKind.Nivalis || kind==PlanetKind.Aequor || kind==PlanetKind.Celeria;

        static bool AcceptsNeighbor(PlanetKind enhancer,BattlePlanet state)
        {
            var kind=state.Kind;
            switch(enhancer)
            {
                case PlanetKind.Anulus:
                case PlanetKind.Limen:
                case PlanetKind.Aequor:
                    return kind==PlanetKind.Venus || kind==PlanetKind.Moon || kind==PlanetKind.Pluto || kind==PlanetKind.Janssen;
                case PlanetKind.Lentis:
                    return kind==PlanetKind.Earth || kind==PlanetKind.Velum;
                case PlanetKind.Celeria:
                    return kind==PlanetKind.Earth || kind==PlanetKind.Velum || kind==PlanetKind.Neptune;
                case PlanetKind.Nivalis:
                    return kind==PlanetKind.Moon || kind==PlanetKind.Mars || kind==PlanetKind.Tylos;
                default:
                    var spec=state.Item.Spec.Planet;
                    return (spec.GravisDamage>0 || spec.LuxDamage>0) && kind!=PlanetKind.Gemini && kind!=PlanetKind.Poltergeist &&
                        kind!=PlanetKind.Lentis && kind!=PlanetKind.Limen;
            }
        }

        static bool HasInterval(PlanetKind kind) => kind==PlanetKind.Earth || kind==PlanetKind.Moon ||
            kind==PlanetKind.Venus || kind==PlanetKind.Phobos || kind==PlanetKind.Janssen ||
            kind==PlanetKind.Velum || kind==PlanetKind.Catena || kind==PlanetKind.Accretio;

        BattlePlanet EnhancingPlanet(PlanetKind kind,int item) =>
            planetEnhancers.TryGetValue((kind,item),out var source) && BattleStateActive(source) ? source : null;

        float PlanetAreaRadius(int item,float radius) =>
            radius*(EnhancingPlanet(PlanetKind.Anulus,item)==null ? 1 : 1+Mathf.Min(.25f,.018f*Stats.Lux));

        float PlanetProjectileSpeed(int item) =>
            EnhancingPlanet(PlanetKind.Celeria,item)==null ? 1 : 1+Mathf.Min(.30f,.02f*Stats.Reson);

        float PlanetSlow(int item,float slow) =>
            EnhancingPlanet(PlanetKind.Nivalis,item)==null ? slow : Mathf.Min(.30f,slow+Mathf.Min(.10f,.012f*Stats.Reson));

        void ResolvePlanetHitSignals()
        {
            foreach(var hit in nativePlanetHits)
            {
                if(!IsPlanetSourceActive(hit.Item,planetEpoch)) continue;
                foreach(var support in activeBattlePlanets)
                {
                    if(!support.Active || support.Item.InstanceId==hit.Item) continue;
                    if(support.Kind==PlanetKind.Gemini) GeminiHit(support,hit);
                    else if(support.Kind==PlanetKind.Trinus) TrinusHit(support,hit.Item);
                    else if(support.Kind==PlanetKind.Poltergeist && support.Window<=Time.time && support.Ready<=Time.time)
                    {
                        support.Window=Time.time+5;support.Target=hit.Enemy;support.TargetId=hit.Target;
                        BattleCue(support,PlanetCueShape.Ember,hit.Point,Vector3.zero,.53f,.7f,fromEnemy:hit.Target);
                    }
                }
                var lens=EnhancingPlanet(PlanetKind.Lentis,hit.Item);
                if(lens!=null && hit.Projectile && Time.time>=lens.Ready)
                {
                    var target=FindBattleTarget(hit.Point,5,hit.Enemy);
                    if(target && Ready(lens,4)) StartBattleShard(lens,hit.Point,PlanetTargetPoint(target,hit.Point)-hit.Point,5.6f,19,hit.Enemy);
                }
                var guard=EnhancingPlanet(PlanetKind.Velaria,hit.Item);
                if(guard!=null && Ready(guard,8))
                {
                    battleShieldItem=guard.Item.InstanceId;battleShield=Mathf.Min(4,.4f*Stats.Totum);
                    battleShieldUntil=Time.time+4;
                    BattleCue(guard,PlanetCueShape.Veil,transform.position+Vector3.up*.83f,Vector3.zero,.9f,4,follow:true);
                }
                var siphon=EnhancingPlanet(PlanetKind.Siphon,hit.Item);
                if(siphon!=null && siphon.Ready<=Time.time && siphon.Window<=Time.time)
                {
                    siphon.Window=Time.time+3;
                    BattleCue(siphon,PlanetCueShape.Orbit,transform.position+Vector3.up,Vector3.zero,.65f,.62f,follow:true);
                }
                var water=EnhancingPlanet(PlanetKind.Aequor,hit.Item);
                if(water!=null && hit.Area!=null && BattleAreaActive(hit.Area) && Time.time>=water.Ready) TryAequor(water,hit.Area);
            }
            nativePlanetHits.Clear();
        }

        void GeminiHit(BattlePlanet state,NativePlanetHit hit)
        {
            if(state.Pair.Other(hit.Item)==0 || !PlanetAlive(hit.Enemy)) return;
            if(state.Targets.TryGetValue(hit.Target,out var other) && other.Until>=Time.time && other.Source!=hit.Item &&
                Ready(state,Mathf.Max(4,6.5f-.1f*Stats.Reson)))
            {
                state.Targets.Remove(hit.Target);
                BattleCue(state,PlanetCueShape.Rebirth,hit.Point,Vector3.zero,1.3f,.68f);
                PlanetStrike(state,hit.Enemy);
            }
            else state.Targets[hit.Target]=new TargetMark{Source=hit.Item,Until=Time.time+3};
        }

        void TrinusHit(BattlePlanet state,int item)
        {
            int other=state.Pair.Other(item);
            if(other==0 || state.Ready>Time.time) return;
            var target=ActivePlanet(other);
            if(target==null) return;
            if(planetCycles.TryGetValue(other,out var timed) && timed.ReadyAt>Time.time && timed.Interval>0)
                timed.ReadyAt=Mathf.Max(Time.time,timed.ReadyAt-Mathf.Min(timed.Interval*.20f,.12f*Stats.Reson));
            else if(target.Ready>Time.time && target.Interval>0)
                target.Ready=Mathf.Max(Time.time,target.Ready-Mathf.Min(target.Interval*.20f,.12f*Stats.Reson));
            else return;
            Ready(state,4);
            BattleCue(state,PlanetCueShape.Orbit,transform.position+Vector3.up*.95f,Vector3.zero,.86f,.55f,follow:true);
        }

        void TryAequor(BattlePlanet state,BattleArea area)
        {
            AstralPlayer target=null;
            float ratio=1;
            foreach(var player in RunDirector.Players)
            {
                if(!player || player.Health.Value<=0 || !CoversPoint(area,player.transform.position)) continue;
                float fraction=player.Health.Value/player.MaxHealth;
                if(fraction>=ratio) continue;
                ratio=fraction;target=player;
            }
            if(!target || !Ready(state,8)) return;
            BattleCue(state,PlanetCueShape.Mist,area.Point,Vector3.zero,area.Radius,.66f);
            HealFromPlanet(state,target,.30f,2.5f);
        }

        void TickLimen(BattleArea area)
        {
            var support=EnhancingPlanet(PlanetKind.Limen,area.Source.Item.InstanceId);
            if(support==null)
            {
                StopBattleCue(area.EdgeVisual);area.EdgeVisual=0;area.EdgeItem=0;
                return;
            }
            bool newEdge=area.EdgeItem!=support.Item.InstanceId;
            if(newEdge || !Mathf.Approximately(area.EdgeRadius,area.Radius))
            {
                StopBattleCue(area.EdgeVisual);
                area.EdgeItem=support.Item.InstanceId;
                area.EdgeRadius=area.Radius;
                float duration=Mathf.Max(.1f,area.Ends-Time.time);
                area.EdgeVisual=BattleCue(support,PlanetCueShape.Edge,area.Point,Vector3.zero,area.Radius,duration,
                    follow:area.Type==PlanetAreaType.Venus);
            }
            if(newEdge)
            {
                area.Inside??=new HashSet<ulong>();
                area.Inside.Clear();
                foreach(var enemy in AstralEnemy.Snapshot)
                    if(CoversEnemy(area.Point,area.Radius,enemy,out _)) area.Inside.Add(enemy.NetworkObjectId);
                return;
            }
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!PlanetAlive(enemy)) continue;
                ulong id=enemy.NetworkObjectId;
                if(!CoversEnemy(area.Point,area.Radius,enemy,out var contact)) { area.Inside.Remove(id);continue; }
                if(!area.Inside.Add(id) || support.Targets.TryGetValue(id,out var mark) && mark.Until>Time.time) continue;
                support.Targets[id]=new TargetMark{Until=Time.time+6};
                if(PlanetStrike(support,enemy)>0) BattleCue(support,PlanetCueShape.Ember,contact,Vector3.zero,.64f,.52f);
            }
        }

        int PlanetChainLength(int planet,Dictionary<int,InventoryItem> items)
        {
            if(!Build.PlanetRecipes.TryGetValue(planet,out var recipe)) return 0;
            int best=0;
            foreach(int id in recipe)
                if(items[id].Spec.Attribute==AttributeKind.Reson) best=Mathf.Max(best,Extend(id,1<<(int)AttributeKind.Reson,1));
            return best;

            int Extend(int id,int seen,int length)
            {
                if(length==4) return length;
                int longest=length;
                foreach(var link in Build.Links)
                {
                    int next=link.A==id ? link.B : link.B==id ? link.A : 0;
                    if(next==0 || !items.TryGetValue(next,out var item) || item.IsPlanet) continue;
                    int bit=1<<(int)item.Spec.Attribute;
                    if((seen&bit)==0) longest=Mathf.Max(longest,Extend(next,seen|bit,length+1));
                }
                return longest;
            }
        }

        void UpdateMethuselah(bool observeBoss)
        {
            var run=RunDirector.Instance;
            if(!run || !IsServer) return;
            int floor=run.Floor.Value.Revision;
            if(methuselahFloor!=floor)
            {
                methuselahFloor=floor;methuselahBossSeen=false;methuselahItem=methuselahStar=methuselahFeeder=0;
            }
            if(methuselahBossSeen)
            {
                if(methuselahStar!=0 && !MethuselahLinkStillPresent()) methuselahStar=0;
                return;
            }
            if(!observeBoss || !AstralEnemy.Snapshot.Any(enemy=>PlanetAlive(enemy) && enemy.Boss.Value)) return;
            methuselahBossSeen=true;
            float distance=float.PositiveInfinity;
            foreach(var source in activeBattlePlanets)
            {
                if(source.Kind!=PlanetKind.Methuselah || !Build.PlanetRecipes.TryGetValue(source.Item.InstanceId,out var recipe)) continue;
                foreach(var star in Inventory)
                {
                    if(!star.OnField || star.IsPlanet || star.Spec.Power!=3 || Array.IndexOf(recipe,star.InstanceId)>=0) continue;
                    float near=FreeField.Distance(star,source.Item);
                    if(near>=distance) continue;
                    foreach(var link in Build.Links)
                    {
                        int feeder=link.A==star.InstanceId ? link.B : link.B==star.InstanceId ? link.A : 0;
                        if(Array.IndexOf(recipe,feeder)<0) continue;
                        distance=near;methuselahItem=source.Item.InstanceId;methuselahStar=star.InstanceId;methuselahFeeder=feeder;
                        break;
                    }
                }
            }
        }

        bool MethuselahLinkStillPresent()
        {
            if(!Build.PlanetRecipes.TryGetValue(methuselahItem,out var recipe) ||
                Array.IndexOf(recipe,methuselahFeeder)<0 || Array.IndexOf(recipe,methuselahStar)>=0) return false;
            return Build.Links.Any(link=>link.A==methuselahFeeder && link.B==methuselahStar ||
                link.B==methuselahFeeder && link.A==methuselahStar);
        }

        int methuselahFlashItem,methuselahFlashFloor;
        float methuselahFlashAt;

        void ShowMethuselahUpgrade()
        {
            if(methuselahFlashItem==0 || Time.time<methuselahFlashAt) return;
            var source=ActivePlanet(methuselahFlashItem);
            methuselahFlashItem=0;
            if(source==null || methuselahFlashFloor!=RunDirector.Instance.Floor.Value.Revision) return;
            BattleCue(source,PlanetCueShape.Ascension,transform.position+Vector3.up,Vector3.zero,1.55f,1.36f,linger:true,follow:true);
        }

        bool UpgradeMethuselahStar()
        {
            if(methuselahStar==0 || !RunDirector.Instance || methuselahFloor+1!=RunDirector.Instance.Floor.Value.Revision ||
                !MethuselahLinkStillPresent()) return false;
            var star=Inventory.Find(item=>item.InstanceId==methuselahStar);
            methuselahStar=0;
            if(star==null || !star.OnField || star.IsPlanet || star.Spec.Power!=3) return false;
            var next=Catalog.Stars.FirstOrDefault(asset=>asset && asset.Spec.Kind==ItemKind.Star &&
                asset.Spec.Power==4 && asset.Spec.Attribute==star.Spec.Attribute);
            if(!next) return false;
            star.Spec=next.Spec;
            FreeField.Move(Inventory,star.InstanceId,star.X,star.Y,true);
            methuselahFlashItem=methuselahItem;
            methuselahFlashFloor=RunDirector.Instance.Floor.Value.Revision;
            methuselahFlashAt=Time.time+.45f;
            return true;
        }
    }
}
