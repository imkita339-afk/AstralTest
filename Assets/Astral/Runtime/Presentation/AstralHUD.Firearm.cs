using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Carbine family: magazine, reload, aim spread, special attacks and the Singularity merge charge around the reticle;
    // stage III choices in the development panel; admin equip of the whole bow line.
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

            float y=DrawMagazine(center,tint,"Пусто · R");
            DrawFirearmSpecial(center,y,tint);
            if(!Player.FirearmCharging) return;
            float charge=Player.FirearmCharge;
            bool afford=Player.Flow.Value>=FirearmRules.MergeCost;
            Color ring=charge>=1 ? afford ? Color.Lerp(tint,Color.white,.4f) : new Color(1,.5f,.4f) : tint;
            for(int i=0;i<36;i++)
            {
                float a=(-216+i*7f)*Mathf.Deg2Rad,b=a+7f*Mathf.Deg2Rad;
                Segment(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*26,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*26,i<charge*36 ? ring : new Color(.27f,.24f,.36f,.8f),charge>=1 ? 2.5f : 1.6f);
            }
            float merged=spec.Shot.Evaluate(Player.Stats)*FirearmRules.MergeFactor*Player.GunAmmo.Value;
            string text=!afford ? "Нужно "+FirearmRules.MergeCost+" Потока" : charge<1 ? "Слияние ×"+Player.GunAmmo.Value :
                "Отпусти ПКМ · "+merged.ToString(CombatDamage.DisplayFormat)+" урона";
            LabelShadow(new Rect(center.x-160,center.y-64,320,26),text,centered);
        }

        // Magazine (or quiver) pips under the reticle; the reload fills the same strip. Returns the y under it.
        float DrawMagazine(Vector2 center,Color tint,string emptyText)
        {
            int capacity=Player.Gun.Magazine,loaded=Player.GunAmmo.Value;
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
            LabelShadow(new Rect(center.x-150,y+16,300,26),reloading ? "Перезарядка" : loaded==0 ? emptyText : loaded+" / "+capacity,centered);
            return y+42;
        }
        // One line for the special attack of a bow or gun: cooldown, missing Flow or the button that starts it.
        void DrawSpecialStatus(Vector2 center,float y,string name,float cost,float cooldown,string ready,Color tint)
        {
            float left=Player.SpecialCooldownLeft;
            string text=left>.05f ? name+" · "+left.ToString("0.0")+" с" : Player.Flow.Value<cost ? name+" · нужно "+cost+" Потока" : ready;
            LabelShadow(new Rect(center.x-220,y,440,26),text,centered);
            if(left<=.05f) return;
            Fill(new Rect(center.x-50,y+26,100,3),new Color(.2f,.17f,.28f,.8f));
            Fill(new Rect(center.x-50,y+26,100*(1-Mathf.Clamp01(left/Mathf.Max(.1f,cooldown))),3),tint);
        }
        void ReticleArc(Vector2 center,float radius,float amount,Color full,float width)
        {
            for(int i=0;i<36;i++)
            {
                float a=(-216+i*7f)*Mathf.Deg2Rad,b=a+7f*Mathf.Deg2Rad;
                Segment(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*radius,i<amount*36 ? full : new Color(.27f,.24f,.36f,.8f),width);
            }
        }
        void DrawFirearmSpecial(Vector2 center,float y,Color tint)
        {
            switch(Player.GunModel)
            {
                case FirearmModel.Carbine:
                    float charge=Player.CometCharge;
                    DrawSpecialStatus(center,y,"Кометная метка",FirearmRules.MarkCost,FirearmRules.MarkCooldown,
                        charge>=1 ? "Выстрел оставит метку" : "Держи прицел · Кометная метка",tint);
                    if(Player.FirearmAiming && charge>0) ReticleArc(center,26,charge,charge>=1 ? new Color(1,.62f,.3f) : tint,charge>=1 ? 2.6f : 1.6f);
                    break;
                case FirearmModel.Squall:
                    float echo=Player.EchoLocalUntil-Time.time;
                    LabelShadow(new Rect(center.x-220,y,440,26),echo>0 ? "Стреляй · эхо бьёт с тобой" : "После рывка · Перекрёстный огонь",centered);
                    if(echo>0) ReticleArc(center,26,echo/FirearmRules.EchoTime,Color.Lerp(tint,Color.white,.3f),2.4f);
                    break;
                case FirearmModel.Buckshot:
                    DrawSpecialStatus(center,y,"Отбой",FirearmRules.RepelCost,FirearmRules.RepelCooldown,"Коротко ПКМ · Отбой",tint);
                    break;
            }
        }
        static string FirearmDetail(int tier,FirearmTuning tuning)
        {
            var model=FirearmRules.ModelFor(tier,tuning);
            string hint=FirearmRules.TuningHint(tuning);
            return FirearmRules.RoundHint(FirearmRules.RoundFor(tier,tuning))+" "+FirearmRules.SpecialName(model)+": "+FirearmRules.SpecialHint(model)+(hint.Length>0 ? " "+hint : "");
        }

        string FirearmControls
        {
            get
            {
                var spec=Player.Gun;
                string shot=spec.Pellets>1 ? spec.Pellets+" дробин · урон от "+spec.PelletCap+" по цели" : spec.Burst>1 ? "очередь из "+spec.Burst : "одиночный";
                string right=Player.GunModel==FirearmModel.Singularity ? "ПКМ — прицел." : "Удерживай ПКМ — прицел.";
                return "ЛКМ — "+shot+". "+right+" R — перезарядка. "+FirearmRules.SpecialName(Player.GunModel)+": "+FirearmRules.SpecialHint(Player.GunModel);
            }
        }
        void DrawFirearmDevelopment(float y)
        {
            var spec=Player.Gun;
            var round=FirearmRules.RoundFor(Player.Evolution.Value,Player.GunTuning.Value);
            Color hue=FirearmRules.Tint(Player.GunModel);
            y=WeaponShowcase(y,WeaponPortraits.Firearm(Player.GunModel),Roman(Player.Evolution.Value),spec.Name,"Снаряд: "+FirearmRules.RoundName(round),hue);
            float shot=spec.Shot.Evaluate(Player.Stats);
            string summary=(spec.Pellets>1 ? "Дробина " : "Выстрел ")+shot.ToString(CombatDamage.DisplayFormat)+" · "+spec.Magazine+" патр. · "+
                Player.GunInterval.ToString("0.00")+" с";
            Text(0,y,238,26,summary,small);
            float hintHeight=InlineHeight(FirearmRules.RoundHint(round),238,small);
            InlineText(new Rect(0,y+26,238,hintHeight),FirearmRules.RoundHint(round),small);
            y+=hintHeight+32;
            float controls=InlineHeight(FirearmControls,238,small);
            InlineText(new Rect(0,y,238,controls),FirearmControls,small);
            var run=RunDirector.Instance;
            bool open=run.Phase.Value==RunPhase.Sanctuary && run.FloorCleared;
            y+=controls+8;
            if(Player.Evolution.Value!=2) return;
            if(!open || run.Sector.Value<3) { Text(0,y,238,60,"Ступень III откроется после зачистки следующего этажа.",small);return; }
            foreach(var tuning in new[]{FirearmTuning.Brace,FirearmTuning.Maneuver,FirearmTuning.Close})
            {
                var next=FirearmRules.ModelFor(3,tuning);
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Firearm(next),"III · пробудить",FirearmRules.For(next).Name,
                    FirearmRules.SpecialName(next),FirearmRules.Tint(next),"firearm-"+tuning,FirearmDetail(3,tuning)))
                    Player.ChooseFirearmTuning(tuning);
                y+=104;
            }
        }
        void DrawFirearmAdmin()
        {
            Text(28,126,800,26,"Лук и огнестрел · нажми на ступень, чтобы сразу её экипировать.",small);
            AdminWeaponTree(WeaponForm.Bow,new Rect(28,156,804,436));
            Text(28,604,800,44,adminMessage,body);
        }
    }
}
