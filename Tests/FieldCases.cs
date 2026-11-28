using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;

static class FieldCases
{
    static InventoryItem Star(int id,float x,float y,AttributeKind attribute=AttributeKind.Gravis,int ports=2)
        => new InventoryItem(id,new ItemSpec{Id="s"+id,Power=10,Ports=ports,Attribute=attribute},new Cell(-1,-1)){X=x,Y=y,OnField=true};
    static InventoryItem Mars(int id,float x=0,float y=0)
        => new InventoryItem(id,new ItemSpec{Id="mars",Kind=ItemKind.Planet,Radius=.36f,Power=0},new Cell(-1,-1)){X=x,Y=y,OnField=true};
    public static void Run(Action<bool,string> check)
    {
        var items=new List<InventoryItem>{Mars(0),Star(1,.54f,0),Star(2,-.54f,0),Star(3,0,.54f,AttributeKind.Reson)};
        var build=FreeField.Evaluate(items);
        check(build.ActivePlanets.SequenceEqual(new[]{0}) && build.Links.Count==3,"Mars activates with two distinct Gravis and a third star");
        check(Math.Abs(build[AttributeKind.Gravis]-8)<.001 && Math.Abs(build[AttributeKind.Reson]-4)<.001,"Each directly linked base-quality star retains forty percent of its power");
        check(Math.Abs(build.Fill-(float)Math.PI/4*(.36f*.36f+3*.18f*.18f))<.0001,"Fill uses physical area and includes large planets");
        items[3].OnField=false;build=FreeField.Evaluate(items,build);
        check(build.ActivePlanets.Count==0 && build[AttributeKind.Reson]==0 && build.Links.Count==2,"Storage immediately breaks contacts and extinguishes Mars");
        check(Math.Abs(build[AttributeKind.Gravis]-8)<.001,"Incomplete planets still dim their connected stars");
        items[3].OnField=true;items[2].Spec.Attribute=AttributeKind.Lux;
        check(FreeField.Evaluate(items).ActivePlanets.Count==0,"Three contacts cannot replace the two-Gravis requirement");
        items[2].Spec.Attribute=AttributeKind.Gravis;items[3].Spec.Attribute=AttributeKind.Gravis;
        check(FreeField.Evaluate(items).ActivePlanets.Count==1,"The third any-star slot may also be Gravis");
        var shared=new List<InventoryItem>{Mars(10,-.54f),Mars(20,.54f),Star(30,0,0,ports:1)};
        build=FreeField.Evaluate(shared);
        check(build.Links.Count==1 && build.Links[0].B==10,"Stable IDs break equal-distance ties within star capacity");
        shared[2].Spec.Ports=2;build=FreeField.Evaluate(shared);
        check(build.Links.Count==2 && Math.Abs(build[AttributeKind.Gravis]-1.6f)<.001,"Two allocated planet links leave sixteen percent of a base-quality star's power");
        shared[2].Spec.Ports=0;check(FreeField.Evaluate(shared).Links.Count==0,"Zero-capacity stars do not link");
        var loyal=new List<InventoryItem>{Mars(40,-.54f),Mars(41,.5f),Star(42,0,0,ports:1)};loyal[2].BoundPlanets.Add(40);
        check(FreeField.Evaluate(loyal).Links.Single().B==40,"An existing contact keeps its slot when another planet gets slightly closer");
        loyal[0].X=-.9f;FreeField.RememberLinks(loyal);
        check(loyal[2].BoundPlanets.SequenceEqual(new[]{41}),"A broken contact releases its slot for another touching planet");
        var loyaltyCopy=FreeField.Clone(loyal);loyaltyCopy[2].BoundPlanets.Clear();
        check(loyal[2].BoundPlanets.Count==1,"Drag prediction cannot mutate authoritative saved contacts");
        var discs=new List<InventoryItem>{Star(1,0,0),Mars(2)};
        FreeField.Move(discs,2,0,0,true);
        check(FreeField.Distance(discs[0],discs[1])>=.47f && discs.All(i=>float.IsFinite(i.X)&&float.IsFinite(i.Y)),"Coincident jelly objects separate without NaNs or deep overlap");
        discs=new List<InventoryItem>{Star(1,.75f,0),Mars(2)};FreeField.Move(discs,2,.55f,0,true);
        check(!discs[0].OnField && discs[1].OnField && FreeField.Evaluate(discs)[AttributeKind.Gravis]==0,"A planet pushes a star over the boundary into inactive storage");
        for(int n=0;n<100;n++) { FreeField.Move(discs,1,-.6f,0,true);FreeField.Move(discs,1,0,0,false); }
        check(discs.Count==2 && discs.Select(i=>i.InstanceId).Distinct().Count()==2,"Repeated storage transfers preserve object identities");
        var dense=Enumerable.Range(0,100).Select(i=>Star(i,0,0)).ToList();
        for(int i=0;i<dense.Count;i++) FreeField.Move(dense,i,0,0,true);
        var active=dense.Where(i=>i.OnField).ToArray();
        check(dense.Count==100 && active.Length<100 && active.All(i=>FreeField.Inside(i,FreeField.HalfSize(dense))),"Dense packing ejects overflow without a global inventory limit");
        check(active.All(a=>active.All(b=>a==b || FreeField.Distance(a,b)>=(a.Radius+b.Radius)*(1-FreeField.SoftCompression)-.003f)),"The dense field converges within bounded jelly compression");
        var reverse=FreeField.Clone(items);reverse.Reverse();
        check(Math.Abs(FreeField.Evaluate(items).Fill-FreeField.Evaluate(reverse).Fill)<.0001,"Build evaluation is independent of inventory order");
        var source=FreeField.Clone(items);check(!FreeField.Move(items,0,float.NaN,0,true) && items[0].X==source[0].X,"Non-finite movement commands leave the inventory unchanged");
        var emptyAccent=HeroBuildAccent.From(FreeField.Evaluate(Array.Empty<InventoryItem>()));
        var luxField=Enumerable.Range(0,36).Select(i=>Star(i,(i%6-2.5f)*.32f,(i/6-2.5f)*.32f,AttributeKind.Lux)).ToArray();
        foreach(var star in luxField) star.Spec.Radius=.16f;
        var packedBuild=FreeField.Evaluate(luxField);
        var packedAccent=HeroBuildAccent.From(packedBuild);
        check(packedBuild.Fill>.7f && packedBuild[AttributeKind.Lux]==360 && packedBuild.Links.Count>0,"A packed field retains its actual fill, star power and connections");
        check(emptyAccent.Dominant==AttributeKind.Lux && packedAccent.Dominant==emptyAccent.Dominant && !emptyAccent.PlanetActive && !packedAccent.PlanetActive,"A packed Lux field and an empty field give the same hero accent");
        var marsAccent=HeroBuildAccent.From(FreeField.Evaluate(items));
        check(marsAccent.Dominant==AttributeKind.Gravis && marsAccent.PlanetActive,"Actual leading power and powered planets still drive their build cues");

        var corner=new List<InventoryItem>{Star(70,.76f,.76f)};FreeField.Move(corner,70,.76f,.76f,true);
        check(corner[0].OnField,"Square corners are genuinely usable, beyond the former circle");
        FreeField.Move(corner,70,.86f,0,true);check(corner[0].OnField,"A small edge overshoot compresses the soft boundary instead of ejecting");
        FreeField.Move(corner,70,.98f,0,true);check(!corner[0].OnField,"Sufficient directed pressure crosses the soft edge into storage");
        var space=Star(80,-.4f,-.4f);space.Spec.Id="spatium";space.Spec.Power=0;space.Spec.FieldExpansion=.25f;
        var expanded=new List<InventoryItem>{space,Star(81,.93f,0)};FreeField.Move(expanded,81,.93f,0,true);
        check(expanded[1].OnField && Math.Abs(FreeField.HalfSize(expanded)*FreeField.HalfSize(expanded)-1.25f)<.0001,"Spatium adds exactly 25 percent of base square area while active");
        var secondSpace=Star(82,0,-.6f);secondSpace.Spec.FieldExpansion=.25f;secondSpace.Spec.Power=0;expanded.Add(secondSpace);
        check(Math.Abs(FreeField.Evaluate(expanded).SpaceBonus-.5f)<.0001,"Multiple Spatium stars add base area without exponential compounding");
        FreeField.Move(expanded,82,0,0,false);FreeField.Move(expanded,80,0,0,false);
        check(!expanded[1].OnField && FreeField.HalfSize(expanded)==1,"Removing Spatium shrinks the square and settles overflow into storage");
        var linked=new List<InventoryItem>{Mars(90),Star(91,.54f,0),Star(92,-.54f,0),Star(93,0,.54f,AttributeKind.Reson)};
        FreeField.Move(linked,90,.2f,-.05f,true);
        check(FreeField.Evaluate(linked).ActivePlanets.Contains(90) && linked[1].X>.65f,"Dragging a planet gently carries its linked stars and keeps activation");
        FreeField.Move(linked,91,.7f,.06f,true);
        check(FreeField.Evaluate(linked).Links.Count==3,"A linked star can pull its group while retaining three contacts");
        FreeField.Move(linked,91,0,0,false);
        check(!FreeField.Evaluate(linked).ActivePlanets.Contains(90),"Explicit storage transfer still releases sticky contacts immediately");
        var history=FreeField.Evaluate(items);items[1].X+=.02f;
        check(FreeField.Evaluate(items,history).Links.Count==FreeField.Evaluate(items).Links.Count,"Late clients derive identical contacts without local hysteresis history");
        var magnetic=new List<InventoryItem>{Mars(100),Star(101,.54f,0),Star(102,-.54f,0),Star(103,0,.54f,AttributeKind.Reson)};
        FreeField.RememberLinks(magnetic);magnetic[1].X+=.07f;
        check(FreeField.Evaluate(magnetic).ActivePlanets.Contains(100),"A retained bond tolerates small separation without flickering planet activation");
        var unattached=FreeField.Clone(magnetic);unattached[1].BoundPlanets.Clear();
        check(!FreeField.Evaluate(unattached).ActivePlanets.Contains(100),"Magnetic retention cannot invent a new link at a distance");
        FreeField.Move(magnetic,100,.06f,0,true);
        check(FreeField.Distance(magnetic[0],magnetic[1])<=magnetic[0].Radius+magnetic[1].Radius+FreeField.ContactTolerance && FreeField.Evaluate(magnetic).ActivePlanets.Contains(100),"Moving a linked group restores stretched contacts with attraction");
        magnetic[1].X=magnetic[0].X+magnetic[0].Radius+magnetic[1].Radius+FreeField.BondReleaseGap+.02f;
        check(!FreeField.Evaluate(magnetic).Links.Any(l=>l.A==101),"Excessive stretch releases a magnetic bond");
        var starPair=new List<InventoryItem>{Star(200,-.18f,0),Star(201,.18f,0)};
        FreeField.RememberLinks(starPair);var starBuild=FreeField.Evaluate(starPair);
        check(starBuild.Links.Count==1 && starPair.All(i=>i.BoundItems.Count==1),"Touching stars create one reciprocal retained connection");
        check(Math.Abs(starBuild[AttributeKind.Gravis]-20)<.001,"Star-star bonds do not apply the planet power penalty");
        FreeField.Move(starPair,200,-.1f,.08f,true);
        check(FreeField.Evaluate(starPair).Links.Count==1 && starPair[1].Y>0,"Dragging a star magnetically carries the other star");
        var copiedPair=FreeField.Clone(starPair);copiedPair.Reverse();
        check(FreeField.Evaluate(copiedPair).Links.Count==1,"Star-star contacts derive identically after serialized peer restoration");
        starPair[1].Spec.Ports=0;
        check(FreeField.Evaluate(starPair).Links.Count==0,"Star-star connection respects both stars' port capacity");
        starPair[1].Spec.Ports=2;FreeField.Move(starPair,201,0,0,false);
        check(FreeField.Evaluate(starPair).Links.Count==0 && starPair.All(i=>i.BoundItems.Count==0),"Storage transfer releases star-star connection at both ends");
        var drag=new GuidedDrag(10,20,15,24);drag.Guide(215,24);drag.Tick(1/60f);
        check(drag.X>10 && drag.X<60 && Math.Abs(drag.Y-20)<.001,"Guided drag accelerates toward the pointer instead of snapping to it");
        var heavier=new GuidedDrag(10,20,15,24,true);heavier.Guide(215,24);heavier.Tick(1/60f);
        check(heavier.X<drag.X,"Planets follow the same pointer with greater inertia");
        for(int n=0;n<120;n++) drag.Tick(1/120f);
        check(Math.Abs(drag.X-210)<.05f && Math.Abs(drag.Y-20)<.001,"Holding a stationary pointer converges while preserving grab offset");
        var release=new GuidedDrag(0,0,0,0);release.Guide(300,0);for(int n=0;n<10;n++) release.Tick(1/60f);
        float releasedAt=release.X;release.Release();release.Guide(1000,0);release.Tick(1/60f);
        check(release.X>releasedAt && release.X<300,"Release keeps inertia without teleporting to the pointer or tracking it afterward");
        for(int n=0;n<120;n++) release.Tick(1/120f);
        check(release.Settled,"Released guided object settles under damping");
        var slowFrames=new GuidedDrag(0,0,0,0);var fastFrames=new GuidedDrag(0,0,0,0);slowFrames.Guide(200,70);fastFrames.Guide(200,70);
        for(int n=0;n<30;n++) slowFrames.Tick(1/30f);for(int n=0;n<120;n++) fastFrames.Tick(1/120f);
        check(Math.Abs(slowFrames.X-fastFrames.X)<.1f && Math.Abs(slowFrames.Y-fastFrames.Y)<.1f,"Guided motion is stable across thirty and one hundred twenty FPS");
    }
}
