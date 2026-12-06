using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Run start: each player chooses one weapon form, which begins at stage I. The server
    // validates the choice (first floor, unlocked form, not yet chosen); the HUD only asks.
    public sealed partial class AstralHUD
    {
        float weaponChoiceShownAt=-1;
        int weaponChoiceHover=-1;
        GUIStyle weaponCardTitle,weaponCardBody,weaponCardStage;
        bool WeaponChoiceOpen => Player && Player.CanChooseWeaponAtStart && Player.PendingReward.Value==0 && !adminOpen && !pauseOpen && !boardOpen && InventoryDepth<=0 &&
            (!menu || !menu.IsOpen);

        static string WeaponPitch(WeaponForm form) => form switch
        {
            WeaponForm.Heavy => "Тяжёлые встречные удары и волна от земли. Медленно, но сокрушительно.",
            WeaponForm.Sword => "Серия из трёх ударов. Удержи ПКМ — выпад сквозь врагов.",
            WeaponForm.Twin => "Две кометы: быстрые короткие удары с обеих сторон.",
            WeaponForm.Emitter => "Дальний луч. Тратит Поток, бьёт первого на линии.",
            WeaponForm.Aegis => "Широкий орбитальный взмах; усиленный удар даёт защиту и парирование.",
            WeaponForm.Firearm => "Карабин на 7 патронов. Дальше — Сингулярность, Шквал или Картечь.",
            WeaponForm.Bow => "Натяни и отпусти тетиву. Дальше — другие луки или карабин.",
            WeaponForm.Imprint => "Удар энергетического хлыста указывает помощникам цель. ПКМ призывает фамильяра. Дальше выбери статую или гончую.",
            _ => "Базовый клинок."
        };
        static Color WeaponHue(WeaponForm form) => form switch
        {
            WeaponForm.Heavy => new Color(.62f,.48f,1),
            WeaponForm.Sword => new Color(.55f,.9f,1),
            WeaponForm.Twin => new Color(1,.68f,.38f),
            WeaponForm.Emitter => new Color(.48f,1,.78f),
            WeaponForm.Aegis => new Color(1,.84f,.42f),
            WeaponForm.Firearm => new Color(1,.78f,.46f),
            WeaponForm.Bow => BowRules.Tint(BowStage.Star),
            WeaponForm.Imprint => new Color(.74f,.5f,1),
            _ => new Color(.8f,.8f,.9f)
        };

        Texture StartingWeaponPicture(WeaponForm form) => form switch
        {
            WeaponForm.Bow => WeaponPortraits.Bow(BowStage.Star),
            WeaponForm.Heavy => WeaponPortraits.Hammer(Player.HammerSpec,HammerBranch.Universal,HammerMastery.None),
            WeaponForm.Sword => WeaponPortraits.Sword(Player.Blade,1),
            WeaponForm.Imprint => WeaponPortraits.Imprint(Player.ImprintSpec,ImprintKind.Familiar),
            _ => null
        };
        void DrawWeaponChoice()
        {
            if(!WeaponChoiceOpen) { weaponChoiceShownAt=-1;return; }
            if(weaponChoiceShownAt<0) weaponChoiceShownAt=Time.unscaledTime;
            if(weaponCardTitle==null)
            {
                weaponCardTitle=new GUIStyle(heading){fontSize=24,alignment=TextAnchor.UpperCenter,wordWrap=true};
                weaponCardBody=new GUIStyle(small){alignment=TextAnchor.UpperCenter,wordWrap=true};
                weaponCardStage=new GUIStyle(heading){fontSize=30,alignment=TextAnchor.MiddleCenter};
            }
            float age=Time.unscaledTime-weaponChoiceShownAt,appear=Gentle ? 1 : Mathf.SmoothStep(0,1,age/.45f);
            var before=GUI.color;
            Fill(new Rect(0,0,width,height),new Color(.02f,.015f,.045f,.72f*appear));
            var weapons=Session.Catalog.Weapons.Where(w=>w && AstralPlayer.StartingForm(w.Form)).ToArray();
            float gap=18,cardW=Mathf.Min(232,(width-64-gap*(weapons.Length-1))/Mathf.Max(1,weapons.Length)),total=weapons.Length*cardW+(weapons.Length-1)*gap,x0=width*.5f-total*.5f,y0=height*.5f-170;
            GUI.color=before*new Color(1,1,1,appear);
            var title=new GUIStyle(heading){alignment=TextAnchor.MiddleCenter,fontSize=40};
            Text(0,y0-118,width,56,"Выбери оружие",title);
            Text(0,y0-62,width,30,"Оно начинает забег на ступени I. Ветки II и III откроются на следующих этажах.",centered);
            int hover=-1;
            for(int i=0;i<weapons.Length;i++)
            {
                var weapon=weapons[i];bool unlocked=Player.WeaponUnlocked(weapon);
                float rise=Gentle ? 0 : (1-Mathf.SmoothStep(0,1,(age-.06f*i)/.4f))*24;
                var card=new Rect(x0+i*(cardW+gap),y0+rise,cardW,330);
                bool over=unlocked && card.Contains(Event.current.mousePosition);
                if(over) hover=i;
                Color hue=WeaponHue(weapon.Form);
                float lift=over ? 1 : 0;
                art.DrawPanel(new Rect(card.x-6,card.y-6-lift*6,card.width+12,card.height+12),new Color(1,1,1,(unlocked ? .95f : .45f)*appear));
                Vector2 emblem=new Vector2(card.center.x,card.y+78-lift*6);
                float pulse=Gentle ? 1 : 1+.06f*Mathf.Sin(Time.unscaledTime*2.2f+i);
                Color glow=hue;glow.a=(unlocked ? .55f+.35f*lift : .18f)*appear;
                HaloAt(emblem,120*pulse*(1+.15f*lift),glow);
                SoftRingAt(emblem,38+4*lift,new Color(hue.r,hue.g,hue.b,(unlocked ? .7f : .25f)*appear));
                if(!Gentle && unlocked) SpikesAt(emblem,96,Time.unscaledTime*12+i*30,new Color(1,1,1,(.35f+.3f*lift)*appear));
                GUI.color=before*new Color(1,1,1,appear*(unlocked ? 1 : .55f));
                var picture=StartingWeaponPicture(weapon.Form);
                if(picture)
                {
                    float w=card.width-8;
                    GUI.DrawTexture(new Rect(card.center.x-w*.5f,emblem.y-w/3.2f,w,w/1.6f),picture,ScaleMode.ScaleToFit,true);
                    GUI.Label(new Rect(card.x+6,card.y+4-lift*6,40,36),"I",weaponCardStage);
                }
                else GUI.Label(new Rect(emblem.x-40,emblem.y-24,80,48),"I",weaponCardStage);
                // The longest word has to fit on one line.
                FitName(weaponCardTitle,weapon.DisplayName.Split(' ').OrderByDescending(s=>s.Length).First(),card.width-32,24);
                GUI.Label(new Rect(card.x+14,card.y+132-lift*6,card.width-28,64),weapon.DisplayName,weaponCardTitle);
                GUI.Label(new Rect(card.x+18,card.y+196-lift*6,card.width-36,96),WeaponPitch(weapon.Form),weaponCardBody);
                string footer=unlocked ? (over ? "Нажми, чтобы взять" : "Доступно") : "Побед для открытия: "+weapon.UnlockVictories;
                GUI.Label(new Rect(card.x+10,card.yMax-40-lift*6,card.width-20,28),footer,centered);
                GUI.color=before*new Color(1,1,1,appear);
                if(unlocked && appear>.6f && GUI.Button(card,GUIContent.none,GUIStyle.none))
                {
                    Player.ChooseStartingWeapon(weapon.Form);
                    GameplayAudio.Play(GameSound.Inventory,Player.NetworkObjectId,Player.transform.position,true);
                }
            }
            if(Event.current.type==EventType.Repaint) weaponChoiceHover=hover;
            GUI.color=before;
        }
    }
}
