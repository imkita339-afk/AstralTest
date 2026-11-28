#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed partial class InterfacePolishVerification
    {
        // Development player: -astral-interface-polish-review <folder> -astral-star-links
        IEnumerator VerifyStarLinks()
        {
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary);
            hud.SetBoardOpen(true);
            yield return Until(()=>hud.InventoryDepth>=1);
            var own=player.Stats;
            InventoryItem Give(string definition)
            {
                int index=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id==definition);
                if(!player.TryAdminGiveStar(index,1,-1,out string message)) throw new Exception(message);
                return player.Inventory.Last();
            }
            var first=Give("mars");
            var second=Give("neptune");
            var samples=new[]
            {
                (Star:Give("anchor"),Single:.4m,Twice:.16m),
                (Star:Give("lumen_1"),Single:1.16m,Twice:.6728m),
                (Star:Give("pulse_2"),Single:1.89m,Twice:1.1907m)
            };

            IEnumerator CheckStar(InventoryItem star,int planets,decimal points)
            {
                var kind=star.Spec.Attribute;
                var value=player.Build.StarContributions[star.InstanceId];
                string amount=kind+" +"+points.ToString("0.####");
                string share=planets==0 ? "Полный вклад." : (points/(decimal)star.Spec.Power).ToString("0.##%");
                string label=$"{star.Spec.Name}, planets={planets}, field={player.Build[kind]:0.####}, hero={player.Stats[kind]:0.####}";
                Check(value.PlanetLinks==planets && Math.Abs(value.Points-(double)points)<.000001 &&
                    Mathf.Abs(player.Build[kind]-(float)points)<.000001f &&
                    Mathf.Abs(player.Stats[kind]-own[kind]-(float)points)<.000001f,label);
                int column=Array.IndexOf(Get<AttributeKind[]>("overviewOrder"),kind);
                var overview=new Vector2(Property<Vector2>("MotionFieldCenter").x+(column-1.5f)*162,68);
                yield return Hover(overview,null,"attribute-"+kind);
                Check(Get<string>("tooltipValue")==((decimal)own[kind]+points).ToString("0.####"),label+" / attribute total");
                yield return HoverItem(star.InstanceId,share);
                string detail=(string)Call("ItemDetailState",player.InventoryPreview.First(i=>i.InstanceId==star.InstanceId));
                Check(hud.InterfaceTooltipText.StartsWith(amount+"\n") && detail.StartsWith(amount+" ") && detail.Contains(share),
                    label+" / hover and details show "+amount+" / "+share);
            }

            foreach(var sample in samples)
            {
                var star=sample.Star;
                float contact=star.Radius+first.Radius;
                yield return PlaceReviewItem(star,Vector2.zero);
                yield return CheckStar(star,0,(decimal)star.Spec.Power);
                yield return PlaceReviewItem(first,Vector2.right*contact);
                yield return CheckStar(star,1,sample.Single);
                yield return PlaceReviewItem(second,Vector2.left*contact);
                yield return Input(EventType.MouseDown,Point(star.InstanceId));
                yield return Input(EventType.MouseUp,Point(star.InstanceId));
                yield return CheckStar(star,2,sample.Twice);
                yield return Capture("tier-"+star.Spec.Power+"-two-planets");
                yield return PlaceReviewItem(first,null);
                yield return CheckStar(star,1,sample.Single);
                yield return PlaceReviewItem(second,null);
                yield return CheckStar(star,0,(decimal)star.Spec.Power);
                yield return PlaceReviewItem(star,null);
                var kind=star.Spec.Attribute;
                Check(player.Build[kind]==0 && player.Stats[kind]==own[kind],"A stored "+kind+" star contributes zero");
            }

            // Prepare both upgrades at the same exit of the two-floor expedition.
            var centers=new[]{Vector2.zero,new Vector2(-.27f,-.56f)};
            var planets=new[]{first,second};
            for(int i=0;i<centers.Length;i++)
            {
                var seed=samples[i].Star;
                var planet=planets[i];
                Vector2 side=i==0 ? Vector2.right : Vector2.left;
                yield return PlaceReviewItem(seed,centers[i]);
                yield return PlaceReviewItem(planet,centers[i]+side*(seed.Radius+planet.Radius));
                yield return CheckStar(seed,1,samples[i].Single);
                var sibling=Give(seed.Spec.Id);
                yield return PlaceReviewItem(sibling,centers[i]+Vector2.up*(seed.Radius+sibling.Radius));
            }
            Check(StarProgression.FusionPairs(player.Inventory).Count==2,"Two equal-quality pairs are prepared at the exit");
            var world=SectorWorld.Instance;
            int revision=run.Floor.Value.Revision;
            run.ClearedRooms.Value|=1<<world.Layout.End;
            player.TeleportOwnerClientRpc(world.PortalPosition);
            Check(run.NextSector(player) && run.Floor.Value.Revision==revision+1,"The cleared exit advances the floor");
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary);
            var gravis=player.Inventory.First(i=>i.InstanceId==samples[0].Star.InstanceId);
            var lux=player.Inventory.First(i=>i.InstanceId==samples[1].Star.InstanceId);
            Check(gravis.Spec.Id=="anchor_1" && lux.Spec.Id=="lumen_2","The transition upgrades the linked stars from I to II and II to III");
            yield return CheckStar(gravis,1,1.16m);
            yield return CheckStar(lux,1,1.89m);

            yield return PlaceReviewItem(first,null);
            yield return PlaceReviewItem(second,null);
            yield return PlaceReviewItem(gravis,null);
            var origin=new Vector2(lux.X,lux.Y);
            yield return PlaceReviewItem(gravis,origin+Vector2.right*(gravis.Radius+lux.Radius));
            var space=Give("spatium");
            yield return PlaceReviewItem(space,origin+Vector2.up*(lux.Radius+space.Radius));
            Check(player.Build.Links.Count==1 && player.Build.Links[0].Joins(gravis.InstanceId,lux.InstanceId) &&
                player.Build.ActivePlanets.Contains(space.InstanceId) &&
                Mathf.Abs(player.Build.SpaceBonus-.25f)<.00001f,"Star-star contact retains full power and Spatium supplies its autonomous field expansion");
            yield return CheckStar(gravis,0,2);
            yield return CheckStar(lux,0,3);
        }

        IEnumerator PlaceReviewItem(InventoryItem item,Vector2? field)
        {
            var bag=Property<Rect>("BagRect");
            Vector2 from;
            if(item.OnField)
            {
                yield return WaitForProjectedItem(item.InstanceId,true);
                from=Point(item.InstanceId);
            }
            else
            {
                hud.SetInterfaceReviewTarget(item.InstanceId);
                int frame=hud.InterfaceReviewRepaints;
                yield return Until(()=>hud.InterfaceReviewRepaints>frame && hud.InterfaceReviewNodeCenter.HasValue &&
                    bag.Contains(hud.InterfaceReviewNodeCenter.Value),4);
                from=hud.InterfaceReviewNodeCenter.Value;
                hud.SetInterfaceReviewTarget(-1);
            }
            yield return Input(EventType.MouseDown,from);
            yield return Input(EventType.MouseUp,from);
            Check(Get<int>("selected")==item.InstanceId,"Inventory selected "+item.Spec.Name);
            Vector2 destination=field.HasValue ? Property<Vector2>("FieldCenter")+field.Value*Property<float>("FieldRadius") :
                new Vector2(bag.center.x,bag.yMax-18);
            yield return Input(EventType.MouseDown,destination);
            yield return Input(EventType.MouseUp,destination);
            yield return Until(()=>item.OnField==field.HasValue,4);
        }
    }
}
#endif
