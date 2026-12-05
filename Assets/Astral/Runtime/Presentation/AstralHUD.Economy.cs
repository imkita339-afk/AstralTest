using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Star dust counter, activity-room prompts and banners, and the merchant and altar windows.
    public sealed partial class AstralHUD
    {
        static ActivityStation requestedStation;
        ActivityStation openStation;
        float stationOpenedAt;
        int merchantTab,exchangeGive=-1;
        Vector2 economyScroll;
        int shownDust=-1,dustGain;
        float dustGainAt=-10;
        GUIStyle economyTitle,economyRight;
        internal bool EconomyOpen => openStation!=ActivityStation.None;
        internal static void RequestStation(ActivityStation station) => requestedStation=station;
        void CloseStation() { openStation=ActivityStation.None;exchangeGive=-1; }

        internal static string ActivityMark(RoomKind kind) => kind switch
        {
            RoomKind.Merchant => "Т",
            RoomKind.Trial => "И",
            RoomKind.Altar => "А",
            RoomKind.Elite => "Э",
            RoomKind.Traps => "Л",
            RoomKind.Planetarium => "Пл",
            _ => ""
        };

        void DrawEconomy()
        {
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            if(!Player || !run || !run.IsSpawned || !world || world.Layout==null) return;
            if(economyTitle==null)
            {
                economyTitle=new GUIStyle(heading){fontSize=30};
                economyRight=new GUIStyle(body){alignment=TextAnchor.MiddleRight,wordWrap=false};
            }
            if(requestedStation!=ActivityStation.None)
            {
                if(boardOpen) SetBoardOpen(false);
                openStation=requestedStation;requestedStation=ActivityStation.None;
                stationOpenedAt=Time.unscaledTime;merchantTab=0;exchangeGive=-1;economyScroll=Vector2.zero;
            }
            if(EconomyOpen && (Player.Health.Value<=0 || boardOpen || adminOpen || pauseOpen || !world.NearStation(openStation,Player.transform.position,AstralPlayer.StationReach+2))) CloseStation();
            if(EconomyOpen && Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.E && Time.unscaledTime-stationOpenedAt>.3f) { CloseStation();Event.current.Use(); }
            DrawDustCounter();
            if(!boardOpen && InventoryDepth==0) DrawActivityBanner(run,world);
            if(openStation==ActivityStation.Merchant) DrawMerchantWindow();
            else if(openStation==ActivityStation.Altar) DrawAltarWindow();
            else if(!boardOpen && InventoryDepth==0 && !CapturesInput) DrawStationPrompt(run,world);
        }

        void DrawDustCounter()
        {
            int dust=Player.Dust.Value;
            if(shownDust>=0 && dust>shownDust) { dustGain=(Time.unscaledTime-dustGainAt<1.6f ? dustGain : 0)+dust-shownDust;dustGainAt=Time.unscaledTime; }
            shownDust=dust;
            float y=height-266;
            Fill(new Rect(30,y,206,34),new Color(.018f,.013f,.045f,.86f));
            Glow(new Vector2(50,y+17),22,new Color(.72f,.9f,1,.9f));
            Fill(new Rect(46,y+13,8,8),new Color(.85f,.95f,1));
            LabelShadow(new Rect(66,y+2,160,30),"Пыль  "+dust+(Player.Blessed.Value ? "  · благословение" : ""),inlineBody);
            float age=Time.unscaledTime-dustGainAt;
            if(age<1.6f)
            {
                var old=GUI.color;GUI.color=new Color(.72f,.92f,1,Mathf.Clamp01((1.6f-age)/.5f));
                LabelShadow(new Rect(150,y-26-age*14,90,26),"+"+dustGain,inlineBody);GUI.color=old;
            }
        }

        void DrawStationPrompt(RunDirector run,SectorWorld world)
        {
            string prompt=null;Vector3 p=Player.transform.position;
            if(world.NearStation(ActivityStation.Merchant,p,AstralPlayer.StationReach)) prompt="E · Торговец звёзд";
            else if(world.NearStation(ActivityStation.Altar,p,AstralPlayer.StationReach)) prompt="E · Алтарь жертв";
            else if(world.NearStation(ActivityStation.Planetarium,p,AstralPlayer.StationReach))
                prompt=Player.PlanetariumClaimed.Value ? "Планета уже выбрана" : run.Phase.Value==RunPhase.Sanctuary ? "E · Выбрать планету" : "Сначала закончи бой";
            else if(!run.TrapChestOpened.Value && world.NearStation(ActivityStation.TrapChest,p,2.8f)) prompt="E · Открыть сундук";
            else if(!run.TrialStarted(world.RoomOfKind(RoomKind.Trial)) && world.NearStation(ActivityStation.Trial,p,AstralPlayer.StationReach))
                prompt=run.ActiveEncounters.Value!=0 ? "Сначала закончи бой" : "E · Начать испытание: "+RunDirector.TrialWaves+" волны на время";
            if(prompt!=null) LabelShadow(new Rect(width*.5f-230,height*.62f,460,36),prompt,centered);
        }

        void DrawActivityBanner(RunDirector run,SectorWorld world)
        {
            string line=null;var trial=run.Trial.Value;
            double now=Unity.Netcode.NetworkManager.Singleton ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;
            if(trial.Active && trial.Room>=0)
            {
                double left=trial.Deadline-now;
                string clock=left>0 ? ((int)left/60)+":"+((int)left%60).ToString("00") : "время вышло";
                line="Испытание · волна "+trial.Wave+"/"+trial.Waves+" · "+clock+" · "+(trial.Flawless ? "без урона" : "урон получен");
            }
            else if(trial.Finished && now-trial.FinishedAt<6)
                line="Испытание пройдено"+(trial.InTime ? " · в срок" : " · не в срок")+
                    (trial.InTime && StarProgression.RoomBonusStar(run.Floor.Value.TopologySeed,trial.Room) ? " · получена звезда" : "")+(trial.Flawless ? " · без урона: бонус" : "");
            else if(run.EliteEnemy.Value!=ulong.MaxValue) line="Элитный враг · пыль и шанс получить звезду";
            else
            {
                int room=world.EncounterRoomAt(Player.transform.position);
                var kind=room>=0 ? world.Layout.Rooms[room].Kind : RoomKind.Combat;
                if(kind==RoomKind.Trial && !run.TrialStarted(room)) line="Испытание · подойди к знаку в центре и нажми E, если хочешь его пройти";
                else if(kind==RoomKind.Traps && !run.TrapChestOpened.Value) line="Арена ловушек · проберись к сундуку между шипами и лазерами";
                else if(kind==RoomKind.Merchant) line="Торговец звёзд · пыль, звёзды и обмен";
                else if(kind==RoomKind.Altar) line="Алтарь · жертва за звезду или благословение";
                else if(kind==RoomKind.Planetarium) line="Планетарий · одна планета из пяти";
            }
            if(line==null) return;
            Fill(new Rect(width*.5f-330,168,660,36),new Color(.018f,.013f,.045f,.78f));
            LabelShadow(new Rect(width*.5f-330,170,660,32),line,centered);
        }

        Rect EconomyWindow(string caption,string subtitle)
        {
            var r=new Rect(width*.5f-430,height*.5f-300,860,600);
            Fill(r,panel);Outline(r,new Color(.48f,.37f,.65f),2);
            Text(r.x+28,r.y+18,560,44,caption,economyTitle);
            Text(r.x+28,r.y+62,640,26,subtitle,small);
            GUI.Label(new Rect(r.xMax-250,r.y+22,222,32),"Пыль: "+Player.Dust.Value,economyRight);
            if(Click(new Rect(r.xMax-150,r.yMax-62,122,42),"Закрыть")) CloseStation();
            Text(r.x+28,r.yMax-52,500,26,"Esc или E — закрыть",small);
            return r;
        }

        static string StarLabel(ItemSpec spec) => spec.Name+" · ранг "+DustEconomy.Roman(DustEconomy.Rank(spec));

        void DrawMerchantWindow()
        {
            var r=EconomyWindow("Торговец звёзд","Покупай и продавай звёзды за пыль. Обменник меняет звезду ранга II на звезду ранга I по твоему выбору.");
            string[] tabs={"Купить","Продать","Обмен II → I"};
            for(int i=0;i<tabs.Length;i++)
                if(Click(new Rect(r.x+28+i*190,r.y+100,180,42),tabs[i],merchantTab==i)) { merchantTab=i;exchangeGive=-1;economyScroll=Vector2.zero; }
            var area=new Rect(r.x+28,r.y+158,r.width-56,r.height-236);
            if(merchantTab==0) DrawMerchantBuy(area);
            else if(merchantTab==1) DrawMerchantSell(area);
            else DrawExchanger(area);
        }

        void DrawMerchantBuy(Rect area)
        {
            var stock=Player.MerchantStock;var stars=Session.Catalog.Stars;
            float y=area.y;
            for(int slot=0;slot<stock.Length;slot++)
            {
                if(stock[slot]<0 || !stars[stock[slot]]) continue;
                var spec=stars[stock[slot]].Spec;int price=DustEconomy.BuyPrice(DustEconomy.Rank(spec));
                bool sold=(Player.MerchantBought.Value&(1<<slot))!=0;
                Fill(new Rect(area.x,y,area.width,58),new Color(.06f,.09f,.14f,.9f));
                Fill(new Rect(area.x+10,y+14,30,30),stars[stock[slot]].Tint);
                Text(area.x+54,y+6,420,28,StarLabel(spec),body);
                InlineText(new Rect(area.x+54,y+32,420,22),spec.Kind==ItemKind.Planet ? PlanetNeeds(spec) : stars[stock[slot]].Description,small);
                if(Click(new Rect(area.xMax-230,y+8,220,42),sold ? "Продано" : "Купить · "+price,!sold,!sold && Player.Dust.Value>=price)) Player.BuyStar(slot);
                y+=66;
            }
            Text(area.x,y+8,area.width,48,"Купленная звезда попадает в Хранилище. Ассортимент обновляется на каждом этаже.",small);
        }

        void DrawMerchantSell(Rect area)
        {
            var items=Player.Inventory.Where(i=>!i.IsPlanet && DustEconomy.IsRankedStar(i.Spec)).OrderByDescending(i=>i.Spec.Power).ThenBy(i=>i.InstanceId).ToArray();
            if(items.Length==0) { Text(area.x,area.y,area.width,60,"Нет звёзд для продажи.",body);return; }
            economyScroll=GUI.BeginScrollView(area,economyScroll,new Rect(0,0,area.width-24,items.Length*62));
            for(int i=0;i<items.Length;i++)
            {
                var item=items[i];float y=i*62;int price=DustEconomy.SellPrice(DustEconomy.Rank(item.Spec));
                Fill(new Rect(0,y,area.width-24,56),new Color(.06f,.09f,.14f,.9f));
                Text(14,y+6,460,28,StarLabel(item.Spec),body);
                Text(14,y+32,460,22,item.OnField ? "На поле" : "В хранилище",small);
                if(Click(new Rect(area.width-264,y+7,230,42),"Продать · +"+price)) Player.SellStar(item.InstanceId);
            }
            GUI.EndScrollView();
        }

        void DrawExchanger(Rect area)
        {
            var give=Player.Inventory.Where(i=>!i.IsPlanet && DustEconomy.Rank(i.Spec)==2).OrderBy(i=>i.InstanceId).ToArray();
            if(exchangeGive>=0 && !give.Any(i=>i.InstanceId==exchangeGive)) exchangeGive=-1;
            float half=(area.width-24)*.5f;
            Text(area.x,area.y,half,28,"1. Отдай звезду ранга II",body);
            if(give.Length==0) Text(area.x,area.y+38,half,60,"Нет звёзд ранга II.",small);
            for(int i=0;i<give.Length && i<6;i++)
                if(Click(new Rect(area.x,area.y+38+i*50,half,42),give[i].Spec.Name+(give[i].OnField ? " · на поле" : ""),exchangeGive==give[i].InstanceId)) exchangeGive=give[i].InstanceId;
            float x=area.x+half+24;
            Text(x,area.y,half,28,"2. Выбери звезду ранга I",body);
            var specs=Session.Catalog.Stars.Select(s=>s ? s.Spec : null).ToArray();
            int row=0;
            foreach(AttributeKind attribute in System.Enum.GetValues(typeof(AttributeKind)))
            {
                int index=DustEconomy.StarIndex(specs,attribute,1);
                if(index<0) continue;
                if(Click(new Rect(x,area.y+38+row*50,half,42),"Получить "+specs[index].Name,false,exchangeGive>=0))
                { Player.ExchangeStar(exchangeGive,index);exchangeGive=-1; }
                row++;
            }
        }

        void DrawAltarWindow()
        {
            var r=EconomyWindow("Алтарь жертв","Каждое подношение — один раз за этаж.");
            float y=r.y+110;
            void Offer(AstralPlayer.AltarOffer offer,string name,string text,string action,bool affordable)
            {
                bool used=Player.AltarOfferUsed(offer);
                Fill(new Rect(r.x+28,y,r.width-56,96),new Color(.06f,.09f,.14f,.9f));
                Text(r.x+44,y+8,520,30,name,body);
                Text(r.x+44,y+40,520,50,text,small);
                if(Click(new Rect(r.xMax-288,y+26,244,44),used ? "Принято" : action,!used,!used && affordable)) Player.UseAltar(offer);
                y+=108;
            }
            int blood=Mathf.CeilToInt(Player.MaxHealth*DustEconomy.AltarBloodShare);
            Offer(AstralPlayer.AltarOffer.Blood,"Кровь за звезду","Отдай "+blood+" HP (35% здоровья) — получи звезду ранга I–II.","Пожертвовать HP",Player.CanAffordBlood);
            Offer(AstralPlayer.AltarOffer.DustStar,"Пыль за звезду","Звезда ранга I–II за "+DustEconomy.AltarStarCost+" пыли.","Отдать "+DustEconomy.AltarStarCost+" пыли",Player.Dust.Value>=DustEconomy.AltarStarCost);
            Offer(AstralPlayer.AltarOffer.Blessing,"Благословение","Полное лечение и восстановление "+(DustEconomy.BlessingRegenPerSecond*100).ToString("0.#")+"% HP в секунду до конца этажа.","Отдать "+DustEconomy.AltarBlessingCost+" пыли",Player.Dust.Value>=DustEconomy.AltarBlessingCost);
        }
    }
}
