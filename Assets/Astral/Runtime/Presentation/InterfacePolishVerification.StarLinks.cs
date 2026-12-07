#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using Unity.Collections;
using Unity.Netcode;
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
            yield return VerifyNeighborField(Give);
            if(Environment.GetCommandLineArgs().Contains("-astral-link-layout-only")) yield break;
            var first=Give("mars");
            var second=Give("neptune");
            var samples=new[]
            {
                (Star:Give("anchor"),Single:.6m,Twice:.36m),
                (Star:Give("lumen_1"),Single:1.2m,Twice:.72m),
                (Star:Give("pulse_2"),Single:1.8m,Twice:1.08m)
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
                yield return PlaceReviewItem(second,Vector2.left*(star.Radius+second.Radius));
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
            yield return CheckStar(gravis,1,1.2m);
            yield return CheckStar(lux,1,1.8m);

            yield return PlaceReviewItem(first,null);
            yield return PlaceReviewItem(second,null);
            yield return PlaceReviewItem(gravis,null);
            var origin=new Vector2(lux.X,lux.Y);
            yield return PlaceReviewItem(gravis,origin+Vector2.right*(gravis.Radius+lux.Radius));
            Check(player.Build.Links.Count==1 && player.Build.Links[0].Joins(gravis.InstanceId,lux.InstanceId),"Star-star contact alone retains full power");
            yield return CheckStar(gravis,0,2);
            yield return CheckStar(lux,0,3);
            foreach(var item in player.Inventory.Where(i=>i.OnField).ToArray()) player.MoveItem(item.InstanceId,0,0,false);
            var space=Give("spatium");player.MoveItem(space.InstanceId,0,0,true);
            Check(!player.Build.ActivePlanets.Contains(space.InstanceId) && player.Build.SpaceBonus==0,"Spatium alone has no expansion");
            var feeds=new[]{Give("shell"),Give("shell"),gravis,lux,Give("pulse")};
            for(int i=0;i<feeds.Length;i++)
            {
                float angle=2*Mathf.PI*i/feeds.Length,distance=space.Radius+feeds[i].Radius;
                player.MoveItem(feeds[i].InstanceId,distance*Mathf.Cos(angle),distance*Mathf.Sin(angle),true);
            }
            Check(player.Build.ActivePlanets.Contains(space.InstanceId) && Mathf.Abs(player.Build.SpaceBonus-.25f)<.00001f,
                "Spatium expands with its five recipe stars inside the base field");
        }

        IEnumerator VerifyNeighborField(Func<string,InventoryItem> give)
        {
            Stage("planet-neighbors/field");
            var fixture=new List<InventoryItem>();
            InventoryItem Place(string definition,Vector2 point)
            {
                var item=give(definition);
                fixture.Add(item);player.MoveItem(item.InstanceId,point.x,point.y,true);
                return item;
            }
            float Radius(string id) => session.Catalog.Star(id).Spec.Radius;
            var left=new Vector2(-.52f,-.2f);
            var enhancer=Place("celeria",left);
            var junction=left+Vector2.right*(enhancer.Radius+Radius("lumen"));
            var feed=Place("lumen",junction);
            var receiver=Place("neptune",junction+Vector2.right*(feed.Radius+Radius("neptune")));
            Place("pulse",left+Vector2.down*(enhancer.Radius+Radius("pulse")));
            var helper=Place("anchor_1",junction+Vector2.up*(feed.Radius+Radius("anchor_1")));
            var right=new Vector2(.53f,.52f);
            var idle=Place("anulus",right);
            Place("lumen",right+Vector2.right*(idle.Radius+Radius("lumen")));
            Place("shell",right+Vector2.left*(idle.Radius+Radius("shell")));
            bool Working(GraphResult graph) => graph.PlanetNeighbors.TryGetValue(enhancer.InstanceId,out int id) && id==receiver.InstanceId &&
                graph.PlanetRecipes.ContainsKey(idle.InstanceId) && !graph.ActivePlanets.Contains(idle.InstanceId);
            var graph=player.Build;
            var star=graph.StarContributions[feed.InstanceId];
            Check(Working(graph) && star.PlanetLinks==2 && star.StrongestNeighborRank==2 && Math.Abs(star.Points-.64)<.000001,
                "Celeria selects Neptune, Anulus has power only, shared Lux keeps 80% twice");
            var replicated=ReadNetworkField();
            Check(Working(replicated) && replicated.StarContributions[feed.InstanceId].Points==star.Points,
                "Netcode inventory bytes restore both neighbor states and the 64% contribution in reverse inventory order");
            Set("selected",enhancer.InstanceId);Set("developmentOpen",false);Set("detailScroll",Vector2.zero);
            hud.SetInterfaceReviewPointer(new Vector2(18,180));yield return WaitForProjectedItem(enhancer.InstanceId,true);
            yield return Wait(.4f);
            Check(((string)Call("ItemDetailState",enhancer)).Contains(receiver.Spec.Name) &&
                ((string)Call("ItemDetailState",idle)).Contains("Питание есть · связка неактивна"),"Field descriptions distinguish selected recipient from power only");
            Check(AstralHUD.ConnectedStarPulse(star.Connected,false,.65f)>AstralHUD.ConnectedStarPulse(star.Connected,false,1.95f)+.9f &&
                AstralHUD.ConnectedStarPulse(true,true,.65f)==AstralHUD.ConnectedStarPulse(true,true,1.95f) &&
                AstralHUD.ConnectedStarPulse(false,false,.65f)==0,"Connected starlight breathes, reduced effects hold it steady");
            const string shot="Planet-links-active-and-inactive";
            var capturedAfter=DateTime.UtcNow.AddSeconds(-1);
            yield return Capture(shot);
            string path=Path.Combine(output,shot+".png");
            yield return Until(()=>File.Exists(path) && File.GetLastWriteTimeUtc(path)>=capturedAfter);
            CheckNeighborMarkPixels(path,enhancer,idle);
            Set("selected",idle.InstanceId);yield return Capture("Planet-links-powered-only");
            yield return WaitForProjectedItem(idle.InstanceId,true);
            hud.SetInterfaceReviewTarget(idle.InstanceId);
            float hitRadius=idle.Radius*Property<float>("FieldRadius");
            foreach(float factor in new[]{.96f,1.04f})
            {
                hud.SetInterfaceReviewPointer(Point(idle.InstanceId)+Vector2.down*(hitRadius*factor));
                int repaint=hud.InterfaceReviewRepaints;yield return Until(()=>hud.InterfaceReviewRepaints>repaint+1);
                Check(Get<bool>("interfaceItemHovered")==(factor<1),"Planet hit boundary matches the physical radius at "+factor);
            }
            hud.SetInterfaceReviewTarget(-1);
            yield return HoverItem(feed.InstanceId,(.64m).ToString("0%"));yield return Capture("Star-rank-II-two-planets");
            player.MoveItem(helper.InstanceId,0,0,false);
            Check(Math.Abs(ReadNetworkField().StarContributions[feed.InstanceId].Points-.36)<.000001,"Storing the only stellar neighbor restores the two unassisted penalties");
            foreach(var sample in new[]{("anchor",.49),("anchor_2",.81),("anchor_3",1.0)})
            {
                var support=Place(sample.Item1,junction+Vector2.up*(feed.Radius+Radius(sample.Item1)));
                Check(Math.Abs(player.Build.StarContributions[feed.InstanceId].Points-sample.Item2)<.000001,
                    "Two planet links with "+support.Spec.Name+" yield "+sample.Item2.ToString("0%"));
                player.MoveItem(support.InstanceId,0,0,false);
            }
            player.MoveItem(receiver.InstanceId,0,0,false);
            replicated=ReadNetworkField();
            Check(replicated.PlanetRecipes.ContainsKey(enhancer.InstanceId) && !replicated.ActivePlanets.Contains(enhancer.InstanceId) &&
                Math.Abs(replicated.StarContributions[feed.InstanceId].Points-.6)<.000001,"Storage releases the real route while Celeria remains powered");
            // Return to the fresh inventory of this isolated development run.
            player.Inventory.RemoveAll(fixture.Contains);
            typeof(AstralPlayer).GetMethod("PublishBoard",Hidden).Invoke(player,null);
            Set("selected",-1);hud.SetInterfaceReviewPointer(null);
        }

        GraphResult ReadNetworkField()
        {
            var snapshot=new InventoryItemState[player.Items.Count];
            for(int i=0;i<snapshot.Length;i++) snapshot[i]=player.Items[i];
            using var writer=new FastBufferWriter(16+128*snapshot.Length,Allocator.Temp);
            writer.WriteNetworkSerializable(snapshot);
            using var reader=new FastBufferReader(writer,Allocator.Temp);
            reader.ReadNetworkSerializable(out InventoryItemState[] restored);
            Check(snapshot.SequenceEqual(restored),"Typed inventory survives the Netcode serializer");
            return FreeField.Evaluate(restored.Reverse().Select(state=>state.Restore(session.Catalog.Star(state.Definition.ToString()).Spec)).ToArray());
        }

        void CheckNeighborMarkPixels(string path,InventoryItem working,InventoryItem idle)
        {
            var frame=new Texture2D(2,2);
            try
            {
                Check(frame.LoadImage(File.ReadAllBytes(path)),"Read the actual capture for the two link markers");
                float scale=Get<float>("scale");
                bool Lit(InventoryItem item,float x,float y)
                {
                    float radius=item.Radius*Property<float>("FieldRadius"),unit=Mathf.Clamp(radius*.18f,4,9);
                    Vector2 point=Point(item.InstanceId)+new Vector2(x*unit,radius*.59f+y*unit);
                    int px=Mathf.RoundToInt(point.x*scale),py=frame.height-1-Mathf.RoundToInt(point.y*scale);
                    for(int dx=-1;dx<=1;dx++) for(int dy=-1;dy<=1;dy++)
                    {
                        var c=frame.GetPixel(px+dx,py+dy);
                        if(c.g>.55f && c.b>.5f) return true;
                    }
                    return false;
                }
                Check(Lit(working,1.5f,.5f) && Lit(working,.5f,.5f) && Lit(working,0,0),"Closed diamonds are visible on the working planet");
                Check(Lit(idle,1.5f,.5f) && Lit(idle,-1.5f,.5f) && !Lit(idle,0,0),"Separated strokes and their dark gap are visible on the inactive planet");
            }
            finally { Destroy(frame); }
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
