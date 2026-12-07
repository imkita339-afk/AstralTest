using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;

static class PlanetLinkCases
{
    static InventoryItem Star(int id,float x,float y,int rank=1,AttributeKind attribute=AttributeKind.Lux)
        => new InventoryItem(id,new ItemSpec{Id="star"+id,Power=rank,Attribute=attribute,Ports=4,Radius=.12f},new Cell(-1,-1))
            {OnField=true,X=x,Y=y};

    static InventoryItem Planet(int id,string kind,float x,float y=0,int stars=1)
        => new InventoryItem(id,new ItemSpec{Id=kind,Kind=ItemKind.Planet,Power=0,Radius=.26f,
            Planet=new PlanetSpec{GravisRequired=0,TotalRequired=stars,LuxDamage=1}},new Cell(-1,-1)){OnField=true,X=x,Y=y};

    public static void Run(Action<bool,string> check)
    {
        var feeder=Star(9,0,0,3,AttributeKind.Gravis);
        var upper=Star(0,0,-.24f);
        var lower=Star(12,0,.24f);
        var far=Star(13,0,.48f,4);
        var field=new List<InventoryItem>{Planet(2,"venus",-.38f),Planet(3,"moon",.38f),feeder,upper,lower,far};
        for(int rank=1;rank<=4;rank++)
        {
            upper.Spec.Power=rank;
            double one=.6+rank*.1,expected=one*one;
            var graph=FreeField.Evaluate(field);
            var contribution=graph.StarContributions[9];
            check(contribution.PlanetLinks==2 && contribution.StrongestNeighborRank==rank &&
                Math.Abs(contribution.RetainedFraction-expected)<.000001 && Math.Abs(graph[AttributeKind.Gravis]-3*expected)<.000001,
                $"Лучший прямой сосед ранга {rank} задаёт коэффициент за каждую из двух планет");
            check(graph.StarContributions[13].Points==4 && graph.StarContributions[13].Connected,
                "Связанная звезда без планеты сохраняет полный вклад");
        }
        upper.Spec.Power=2;
        FreeField.RememberLinks(field);
        var prediction=new InventoryDragPrediction(field,10);
        var store=new InventoryDragCommand(1,upper.InstanceId,InventoryDragMode.Single,begin:true,move:true,onField:false,end:true);
        var preview=prediction.Preview(store);
        var projected=FreeField.Evaluate(preview).StarContributions[9];
        check(projected.StrongestNeighborRank==1 && Math.Abs(projected.RetainedFraction-.49)<.000001 &&
            Math.Abs(FreeField.Evaluate(field).StarContributions[9].RetainedFraction-.64)<.000001,
            "Предпросмотр снятия сильного соседа оставляет слабого, не меняя подтверждённое поле");
        var server=FreeField.Clone(field);
        new InventoryDragModel().Apply(server,store);
        prediction.Enqueue(store);
        prediction.Acknowledge(1,11,server.AsEnumerable().Reverse().ToArray(),InventoryDragState.Idle);
        check(FreeField.Evaluate(prediction.Items).StarContributions[9].RetainedFraction==projected.RetainedFraction &&
            prediction.Items.Single(item=>item.InstanceId==0).BoundItems.Count==0,
            "Подтверждённое Хранилище и пересобранный снимок совпадают с предпросмотром");
        feeder.Spec.Ports=2;
        var capped=FreeField.Evaluate(field).StarContributions[9];
        check(capped.PlanetLinks==2 && capped.StrongestNeighborRank==0 && Math.Abs(capped.RetainedFraction-.36)<.000001,
            "Касание без свободного порта и сильная звезда через посредника не возмещают штраф");
        feeder.Spec.Ports=4;FreeField.Detach(field,feeder.InstanceId);
        var detached=FreeField.Evaluate(field).StarContributions[9];
        check(!detached.Connected && detached.Points==3,"Отсоединённая звезда получает полный базовый вклад");
        var mutual=new[]{Planet(4,"mars",-.5f),Star(2,-.12f,0),Star(0,.12f,0,3),Planet(3,"mars",.5f)};
        var both=FreeField.Evaluate(mutual).StarContributions;
        check(Math.Abs(both[2].Points-.9)<.000001 && Math.Abs(both[0].Points-2.1)<.000001,
            "Две питающие звезды учитывают ранг друг друга на обоих концах связи");
        mutual[2].Spec.Power=8;
        check(FreeField.Evaluate(mutual).StarContributions[2].StrongestNeighborRank==1,
            "Силу звезды из старого каталога нельзя принять за IV ранг");

        foreach(var sample in new[]{
            ("anulus","venus","mars"),("limen","janssen","earth"),("aequor","pluto","neptune"),
            ("lentis","velum","neptune"),("celeria","neptune","mars"),("nivalis","tylos","venus"),
            ("velaria","mars","poltergeist"),("siphon","earth","gemini")})
        {
            var source=Planet(8,sample.Item1,-.38f);
            var target=Planet(0,sample.Item2,.38f);
            var circuit=new[]{source,Star(5,0,0),target};
            var working=FreeField.Evaluate(circuit);
            check(working.PlanetNeighbors.TryGetValue(8,out int receiver) && receiver==0 && working.ActivePlanets.Contains(8),
                sample.Item1+" выбирает подходящую планету через общую звезду, включая ID 0");
            target.Spec.Id=sample.Item3;
            var idle=FreeField.Evaluate(circuit);
            check(idle.PlanetRecipes.ContainsKey(8) && !idle.ActivePlanets.Contains(8) && !idle.PlanetNeighbors.ContainsKey(8),
                sample.Item1+" с питанием и неподходящим соседом оставляет способность неактивной");
        }

        var center=Planet(4,"pons",0,stars:2);center.Spec.Planet.DistinctAttributes=true;
        var left=Star(1,-.38f,0,attribute:AttributeKind.Reson);
        var right=Star(2,.38f,0);
        var enhancer=Planet(7,"celeria",-.76f);
        var receiverPlanet=Planet(0,"neptune",.76f);
        var bridge=new List<InventoryItem>{center,left,right,enhancer,receiverPlanet};
        var via=FreeField.Evaluate(bridge);
        check(via.PlanetNeighbors[7]==0 && via.ActivePlanets.Contains(4),"Pons проводит выбранную связку через две разные звезды");
        var duplicate=Planet(9,"celeria",-.38f,.38f);
        bridge.Insert(0,duplicate);
        check(!FreeField.Evaluate(bridge).ActivePlanets.Contains(9),"Два одинаковых усилителя не занимают одного получателя");
        bridge.Remove(duplicate);
        var closer=Planet(3,"neptune",-.38f,.38f);bridge.Add(closer);
        var direct=FreeField.Evaluate(bridge);
        check(direct.PlanetNeighbors[7]==3 && direct.PlanetRecipes.ContainsKey(4) && !direct.ActivePlanets.Contains(4),
            "Ближний прямой получатель оставляет полностью запитанный обходной Pons неактивным");
        closer.OnField=false;right.OnField=false;
        var lost=FreeField.Evaluate(bridge);
        check(!lost.PlanetRecipes.ContainsKey(4) && !lost.ActivePlanets.Contains(7),"Снятие одной опоры сразу отключает мост и усилитель");

        var middle=Planet(4,"trinus",0,stars:2);
        var pairField=new[]{middle,Star(1,-.38f,0,attribute:AttributeKind.Gravis),Star(2,.38f,0),
            Planet(0,"earth",-.76f),Planet(5,"venus",.76f)};
        var pairs=FreeField.Evaluate(pairField);
        check(pairs.PlanetPairs[4].TryGetOther(5,out int first) && first==0 && pairs.ActivePlanets.Contains(4),
            "Trinus получает двух разных периодических соседей через разные звёзды");
        pairField[3].X=.76f;pairField[3].Y=.02f;
        check(!FreeField.Evaluate(pairField).ActivePlanets.Contains(4),"Две соседки на одной звезде не включают Trinus");
        pairField[3].X=-.76f;pairField[3].Y=0;pairField[3].Spec.Id="mars";
        check(!FreeField.Evaluate(pairField).ActivePlanets.Contains(4),"Trinus требует периодического эффекта у обеих соседок");
        middle.Spec.Id="gemini";
        var gemini=FreeField.Evaluate(pairField.Reverse().ToArray());
        check(gemini.PlanetPairs[4].First==0 && gemini.StarContributions[1].GeminiProtected &&
            gemini.StarContributions[1].Points==1 && gemini.StarContributions[2].Points==1,
            "Gemini сохраняет полный вклад ровно двух общих звёзд независимо от порядка снимка");
        var third=Planet(10,"mars",.38f,.38f);
        var extra=FreeField.Evaluate(pairField.Append(third).ToArray()).StarContributions[2];
        check(extra.PlanetLinks==3 && !extra.GeminiProtected && Math.Abs(extra.RetainedFraction-.216)<.000001,
            "Третья планета снимает особое освобождение Gemini с её звезды");
    }
}
