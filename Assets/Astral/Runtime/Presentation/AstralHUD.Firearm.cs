using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Carbine family: magazine, reload, aim spread and the Singularity merge charge around the reticle;
    // stage II/III choices in the development panel; admin equip.
    public sealed partial class AstralHUD
    {
        void DrawFirearmReadiness()
        {
            if(!Player.HasFirearm || Player.Health.Value<=0) return;
            var spec=Player.Gun;
            Vector2 center=new Vector2(width*.5f,height*.5f);
            Color tint=FirearmRules.Tint(Player.GunModel);

            // Spread marks at the real cone edge.
            var camera=Camera.main;
            if(camera)
            {
                float half=Mathf.Tan(Player.FirearmSpread*Mathf.Deg2Rad)/Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad)*height*.5f;
                float gap=Mathf.Clamp(half,4,90)+3;
                Color mark=new Color(tint.r,tint.g,tint.b,.85f);
                Fill(new Rect(center.x-gap-9,center.y-1,9,2),mark);Fill(new Rect(center.x+gap,center.y-1,9,2),mark);
                Fill(new Rect(center.x-1,center.y-gap-9,2,9),mark);Fill(new Rect(center.x-1,center.y+gap,2,9),mark);
            }

            // Magazine pips under the reticle; the reload fills the same strip.
            int capacity=spec.Magazine,loaded=Player.GunAmmo.Value;
            float pip=capacity>8 ? 7 : 10,space=capacity>8 ? 3 : 4,total=capacity*pip+(capacity-1)*space,x0=center.x-total*.5f,y=center.y+46;
            bool reloading=Player.GunReloading;
            float progress=Player.GunReloadProgress;
            for(int i=0;i<capacity;i++)
            {
                var r=new Rect(x0+i*(pip+space),y,pip,14);
                Fill(new Rect(r.x-1,r.y-1,r.width+2,r.height+2),new Color(0,0,0,.55f));
                bool full=reloading ? (i+1f)/capacity<=progress : i<loaded;
                Fill(r,full ? (reloading ? new Color(tint.r,tint.g,tint.b,.45f) : tint) : new Color(.2f,.17f,.28f,.8f));
            }
            string state=reloading ? "Перезарядка" : loaded==0 ? "Пусто · R" : loaded+" / "+capacity;
            LabelShadow(new Rect(center.x-150,y+16,300,26),state,centered);

            if(!Player.FirearmCharging) return;
            float charge=Player.FirearmCharge;
            bool afford=Player.Flow.Value>=FirearmRules.MergeCost;
            Color ring=charge>=1 ? afford ? Color.Lerp(tint,Color.white,.4f) : new Color(1,.5f,.4f) : tint;
            for(int i=0;i<36;i++)
            {
                float a=(-216+i*7f)*Mathf.Deg2Rad,b=a+7f*Mathf.Deg2Rad;
                Segment(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*26,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*26,i<charge*36 ? ring : new Color(.27f,.24f,.36f,.8f),charge>=1 ? 2.5f : 1.6f);
            }
            float merged=spec.Shot.Evaluate(Player.Stats)*FirearmRules.MergeFactor*loaded;
            string text=!afford ? "Нужно "+FirearmRules.MergeCost+" Потока" : charge<1 ? "Слияние ×"+loaded :
                "Отпусти ПКМ · "+merged.ToString(CombatDamage.DisplayFormat)+" урона";
            LabelShadow(new Rect(center.x-160,center.y-64,320,26),text,centered);
        }

        string FirearmControls
        {
            get
            {
                var spec=Player.Gun;
                string shot=spec.Pellets>1 ? spec.Pellets+" дробин · урон от "+spec.PelletCap+" по цели" : spec.Burst>1 ? "очередь из "+spec.Burst : "одиночный";
                string right=Player.GunModel==FirearmModel.Singularity ? "ПКМ — прицел; удержи ПКМ 0,95 с — слияние патронов за "+FirearmRules.MergeCost+" Потока." : "Удерживай ПКМ — прицел.";
                return "ЛКМ — "+shot+". "+right+" R — перезарядка.";
            }
        }
        void DrawFirearmDevelopment(float y)
        {
            var spec=Player.Gun;
            var round=FirearmRules.RoundFor(Player.Evolution.Value,Player.GunTuning.Value);
            Color hue=FirearmRules.Tint(Player.GunModel);
            string name=Player.Evolution.Value>=3 ? spec.Name : Player.Evolution.Value==2 ? "Карабин · "+FirearmRules.TuningName(Player.GunTuning.Value) : "Карабин";
            y=WeaponShowcase(y,WeaponPortraits.Firearm(Player.GunModel),Roman(Player.Evolution.Value),name,"Снаряд: "+FirearmRules.RoundName(round),hue);
            float shot=spec.Shot.Evaluate(Player.Stats);
            string summary=(spec.Pellets>1 ? "Дробина " : "Выстрел ")+shot.ToString(CombatDamage.DisplayFormat)+" · "+spec.Magazine+" патр. · "+
                Player.GunInterval.ToString("0.00")+" с";
            Text(0,y,238,26,summary,small);
            float hintHeight=InlineHeight(FirearmRules.RoundHint(round),238,small);
            InlineText(new Rect(0,y+26,238,hintHeight),FirearmRules.RoundHint(round),small);
            y+=hintHeight+32;
            Text(0,y,238,98,FirearmControls,small);
            var run=RunDirector.Instance;
            bool open=run.Phase.Value==RunPhase.Sanctuary && run.FloorCleared;
            y+=100;
            if(Player.Evolution.Value==1)
            {
                if(!open || run.Sector.Value<2) { Text(0,y,238,60,"Настройка II откроется после зачистки следующего этажа.",small);return; }
                Text(0,y,238,24,"Выбери настройку II",body);y+=30;
                foreach(var tuning in new[]{FirearmTuning.Brace,FirearmTuning.Maneuver,FirearmTuning.Close})
                {
                    var next=FirearmRules.ModelFor(3,tuning);
                    var family=FirearmRules.RoundFor(2,tuning);
                    var rect=new Rect(0,y,WeaponArtWidth,96);
                    if(WeaponOption(rect,WeaponPortraits.Firearm(next),"II · ведёт к «"+FirearmRules.For(next).Name+"»",FirearmRules.TuningName(tuning),
                        "Снаряд: "+FirearmRules.RoundName(family),FirearmRules.Tint(next),"firearm-"+tuning,
                        FirearmRules.TuningHint(tuning)+"\n"+FirearmRules.RoundHint(family)))
                        Player.ChooseFirearmTuning(tuning);
                    y+=104;
                }
            }
            else if(Player.Evolution.Value==2)
            {
                var next=FirearmRules.ModelFor(3,Player.GunTuning.Value);
                var family=FirearmRules.RoundFor(3,Player.GunTuning.Value);
                bool ready=open && run.Sector.Value>=3;
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Firearm(next),ready ? "III · пробудить" : "III · следующий этаж",FirearmRules.For(next).Name,
                    "Снаряд: "+FirearmRules.RoundName(family),FirearmRules.Tint(next),"firearm-next",FirearmRules.RoundHint(family),ready,ready))
                    Player.MasterWeapon();
                if(!ready) Text(0,y+102,238,40,"«"+FirearmRules.For(next).Name+"» откроется после следующего этажа.",small);
            }
        }
        void DrawFirearmAdmin()
        {
            Text(28,131,800,42,"Выбери ствол, чтобы сразу экипировать его.",body);
            var options=new (string Label,int Tier,FirearmTuning Tuning)[]
            {
                ("I · Карабин",1,FirearmTuning.None),("III · Сингулярность",3,FirearmTuning.Brace),
                ("III · Шквал",3,FirearmTuning.Maneuver),("III · Картечь",3,FirearmTuning.Close),
                ("II · Упор",2,FirearmTuning.Brace),("II · Манёвр",2,FirearmTuning.Maneuver),("II · Сближение",2,FirearmTuning.Close)
            };
            for(int i=0;i<options.Length;i++)
            {
                var o=options[i];
                var rect=new Rect(28+(i%4)*202,190+(i/4)*58,194,48);
                bool current=Player.HasFirearm && Player.Evolution.Value==o.Tier && (o.Tier==1 || Player.GunTuning.Value==o.Tuning);
                if(Click(rect,o.Label,current)) Player.TryAdminEquipFirearm(o.Tier,o.Tuning,out adminMessage);
            }
            Text(28,320,800,44,adminMessage,body);
        }
    }
}
