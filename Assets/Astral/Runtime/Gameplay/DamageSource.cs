using System;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum DamageOrigin : byte { None, Weapon, Item }
    public enum DamageMove : byte { Hit, Alternate, Slash, Thrust, Echo, Blink, Special, Fall, Throw, Airburst, Spin, Decay, Seal, Rain, Mark, Vibration, ImprintCopy, Summon, Whip }

    // What dealt a hit, captured on the server at the moment of contact. A weapon source
    // keeps the evolution it had then, so a run's statistics follow the weapon's upgrades.
    public struct DamageSource : INetworkSerializable, IEquatable<DamageSource>
    {
        public DamageOrigin Origin;
        public WeaponForm Form;
        public byte Tier, Branch, Mastery;
        public DamageMove Move;
        public short Item;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Origin);s.SerializeValue(ref Form);s.SerializeValue(ref Tier);s.SerializeValue(ref Branch);
            s.SerializeValue(ref Mastery);s.SerializeValue(ref Move);s.SerializeValue(ref Item);
        }
        public bool Equals(DamageSource o) => Origin==o.Origin && Form==o.Form && Tier==o.Tier && Branch==o.Branch && Mastery==o.Mastery && Move==o.Move && Item==o.Item;
        public override bool Equals(object obj) => obj is DamageSource o && Equals(o);
        public override int GetHashCode() => ((((int)Origin*31+(int)Form)*31+Tier)*31+Branch)*31+Mastery+(int)Move*7919+Item*104729;

        public static DamageSource ForItem(string id)
        {
            var stars=AstralSession.Instance ? AstralSession.Instance.Catalog.Stars : null;
            int index=stars==null ? -1 : Array.FindIndex(stars,s=>s && s.Spec.Id==id);
            return new DamageSource{Origin=DamageOrigin.Item,Item=(short)index};
        }
        // One upgrade step of one weapon: moves of the same step share it.
        public DamageSource Upgrade => new DamageSource{Origin=Origin,Form=Form,Tier=Tier,Branch=Branch,Mastery=Mastery};

        public StarAsset ItemAsset
        {
            get
            {
                var stars=AstralSession.Instance ? AstralSession.Instance.Catalog.Stars : null;
                return stars!=null && Item>=0 && Item<stars.Length ? stars[Item] : null;
            }
        }
        public string ItemName { get { var asset=ItemAsset;return asset ? asset.Spec.Name : "Предмет"; } }
        public Color ItemTint { get { var asset=ItemAsset;return asset ? asset.Tint : new Color(.68f,.42f,1); } }

        static string Roman(int tier) => tier>=3 ? "III" : tier==2 ? "II" : "I";
        public string UpgradeLabel
        {
            get
            {
                if(Origin!=DamageOrigin.Weapon) return Origin==DamageOrigin.Item ? ItemName : "Прочее";
                if(Form==WeaponForm.Sword) return AstralPlayer.SwordTierLabel(Mathf.Max(1,(int)Tier));
                if(Form==WeaponForm.Imprint)
                {
                    if(Tier>=3 && Mastery==0) return Branch==1 ? "III · Переход" : "III · Маскарад";
                    return ImprintForms.Label((ImprintKind)(Tier>=3 ? Mastery : Branch));
                }
                if(Form==WeaponForm.Firearm) return FirearmRules.Label(Mathf.Max(1,(int)Tier),(FirearmTuning)Branch);
                if(Form==WeaponForm.Bow) return BowRules.Label((BowStage)Branch);
                if(Form==WeaponForm.Heavy)
                {
                    var branch=(HammerBranch)Branch;var mastery=(HammerMastery)Mastery;
                    if(branch==HammerBranch.Vibration) return (mastery==HammerMastery.None ? "II · " : "III · ")+AstralPlayer.VibrationName(mastery);
                    if(mastery!=HammerMastery.None)
                        return "III · "+(mastery==HammerMastery.Airburst ? "Взрывной бумеранг" : mastery==HammerMastery.Ricochet ? "Бумеранг-рикошет" : "Топор · вращение");
                    if(branch==HammerBranch.ChargedThrow) return "II · Бумеранг";
                    if(branch==HammerBranch.Axe) return "II · Топор";
                    return "I · Гравимолот";
                }
                var weapons=AstralSession.Instance ? AstralSession.Instance.Catalog : null;
                string name=weapons ? weapons.Weapon(Form).DisplayName : Form.ToString();
                string technique=Tier>=2 ? ((WeaponTechnique)Branch==WeaponTechnique.Decay ? " · распад" : (WeaponTechnique)Branch==WeaponTechnique.Focus ? " · фокус" : "") : "";
                return Roman(Mathf.Max(1,(int)Tier))+" · "+name+technique;
            }
        }
        public string MoveLabel => Move switch
        {
            DamageMove.Alternate => "особый удар",
            DamageMove.Slash => "рубящие",
            DamageMove.Thrust => "выпад",
            DamageMove.Echo => "эхо «Тени»",
            DamageMove.Vibration => "вибрация",
            DamageMove.Blink => "рассечение",
            DamageMove.Special => "заряженный",
            DamageMove.Fall => "падение",
            DamageMove.Throw => "бросок",
            DamageMove.Airburst => "взрыв",
            DamageMove.Spin => "вращение",
            DamageMove.Decay => "распад",
            DamageMove.Seal => "печать",
            DamageMove.ImprintCopy => "оттиск",
            DamageMove.Summon => "призыв",
            DamageMove.Whip => "хлыст",
            DamageMove.Rain => "град стрел",
            DamageMove.Mark => "взрыв метки",
            _ => "удары"
        };
    }

    public sealed partial class AstralPlayer
    {
        internal DamageSource WeaponDamage(DamageMove move)
        {
            bool hammer=Form.Value==WeaponForm.Heavy;
            return new DamageSource{Origin=DamageOrigin.Weapon,Form=Form.Value,Tier=(byte)Mathf.Clamp(Evolution.Value,0,255),Move=move,Item=-1,
                Branch=hammer ? (byte)HammerSpecialization.Value : Form.Value==WeaponForm.Imprint ? (byte)(Evolution.Value>=3 ? ImprintForms.Parent(ImprintNode.Value) : ImprintNode.Value) : HasFirearm ? (byte)GunTuning.Value : HasBow ? (byte)BowNode.Value : (byte)ActiveTechnique,
                Mastery=hammer ? (byte)HammerTechnique.Value : HasImprint && Evolution.Value>=3 ? (byte)ImprintNode.Value : HasFirearm ? (byte)GunModel : (byte)0};
        }
    }
}
