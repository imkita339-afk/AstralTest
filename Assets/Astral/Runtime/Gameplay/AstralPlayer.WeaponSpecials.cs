using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public struct WeaponMark : INetworkSerializable, IEquatable<WeaponMark>
    {
        public ulong Target;
        public double Began,Ends;
        public WeaponMarkKind Kind;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Target);s.SerializeValue(ref Began);s.SerializeValue(ref Ends);s.SerializeValue(ref Kind); }
        public bool Equals(WeaponMark o) => Target==o.Target && Began==o.Began && Ends==o.Ends && Kind==o.Kind;
        public override bool Equals(object obj) => obj is WeaponMark o && Equals(o);
        public override int GetHashCode() => Target.GetHashCode()*31+(int)Kind;
    }

    // Shared by the bows and the guns: one special cooldown, one marked enemy, and the gun specials.
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<WeaponMark> MarkedEnemy=new NetworkVariable<WeaponMark>();
        public readonly NetworkVariable<double> SpecialReadyAt=new NetworkVariable<double>();
        public float SpecialCooldownLeft => Mathf.Max(0,(float)(SpecialReadyAt.Value-CombatTime));
        public bool SpecialReady => CombatTime>=SpecialReadyAt.Value;
        void StartSpecialCooldown(float seconds) => SpecialReadyAt.Value=CombatTime+seconds;

        internal Color RoundTint(FirearmRound family)
        {
            Color tint=family is FirearmRound.Arrow or FirearmRound.Beacon or FirearmRound.StarRay or FirearmRound.ChaseMarker or FirearmRound.ChaseArrow ? BowRules.Tint(BowNode.Value) : FirearmRules.RoundTint(family);
            tint.a=PlanetVfxStyle.Opacity(this);return tint;
        }

        // ---------------------------------------------------------------- marks
        public bool TryMarkedEnemy(WeaponMarkKind kind,out AstralEnemy enemy)
        {
            var mark=MarkedEnemy.Value;
            enemy=null;
            return kind!=WeaponMarkKind.None && mark.Kind==kind && TryResolveMark(mark,out enemy);
        }
        internal bool TryResolveMark(WeaponMark mark,out AstralEnemy enemy)
        {
            enemy=null;
            if(CombatTime>=mark.Ends || !NetworkManager) return false;
            return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(mark.Target,out var body) && body.TryGetComponent(out enemy) && enemy.Health.Value>0;
        }
        void SetMark(AstralEnemy enemy,WeaponMarkKind kind,float seconds)
        {
            if(!enemy || !enemy.IsSpawned) return;
            MarkedEnemy.Value=new WeaponMark{Target=enemy.NetworkObjectId,Kind=kind,Began=CombatTime,Ends=CombatTime+seconds};
        }
        void ClearMark() => MarkedEnemy.Value=default;

        // Карабин: the mark bursts over its carrier and everyone close to it.
        void BlowCometMark(AstralEnemy carrier,Vector3 point,PlanetAttack planetAttack)
        {
            ClearMark();
            float damage=FirearmRules.MarkBlast.Evaluate(Stats);
            CometBlastClientRpc(point);
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                if(enemy!=carrier && !enemy.TryBodySphere(point,FirearmRules.MarkRadius,out _)) continue;
                enemy.TakeWeaponDamage(damage,this,DamageMove.Mark,point,planetAttack,enemy.CombatCenter);
            }
        }
        [ClientRpc] void CometBlastClientRpc(Vector3 center)
        {
            GameplayAudio.Play(GameSound.HammerHit,NetworkObjectId,center,IsOwner);
            BowVfx.Blast(center,FirearmRules.MarkRadius,RoundTint(FirearmRound.MarkComet));
            if(IsOwner && orbitCamera && orbitCamera.Target==transform) orbitCamera.Shake(.12f,.2f,Vector3.up);
        }

        // ---------------------------------------------------------------- Шквал: the echo of a dash
        float echoUntil;Vector3 echoEye;
        // Owner prediction for the reticle hint.
        internal float EchoLocalUntil { get; private set; }
        void WeaponDashLocal()
        {
            if(HasFirearm && GunModel==FirearmModel.Squall && GunAmmo.Value>Gun.Burst && !GunReloading) EchoLocalUntil=Time.time+FirearmRules.EchoTime;
        }
        void WeaponDashServer(Vector3 direction)
        {
            if(HasFirearm && GunModel==FirearmModel.Squall && GunAmmo.Value>Gun.Burst && !GunReloading)
            {
                echoEye=GunEye;echoUntil=Time.time+FirearmRules.EchoTime;
                GunEchoClientRpc(echoEye,direction,true);
            }
            ChaseDashServer();
        }
        [ClientRpc] void GunEchoClientRpc(Vector3 eye,Vector3 facing,bool appears)
        {
            if(appears) BowVfx.Echo(this,eye,facing,FirearmRules.EchoTime,RoundTint(FirearmRound.Tempest));
            else { BowVfx.EchoFires(this,facing);EchoLocalUntil=0; }
        }

        // ---------------------------------------------------------------- Картечь: Отбой
        [ServerRpc] void GunRepelServerRpc(Vector3 aim)
        {
            if(!GunAllowed || !HasFirearm || GunModel!=FirearmModel.Buckshot || !SpecialReady || Flow.Value<FirearmRules.RepelCost ||
                GunAmmo.Value<=0 || GunReloading || !ValidAim(aim)) return;
            Flow.Value-=FirearmRules.RepelCost;GunAmmo.Value--;StartSpecialCooldown(FirearmRules.RepelCooldown);
            // The step back makes room for the next shot: it follows almost at once.
            gunServerNext=Time.time+.18f;NotePlanetAim(aim);MarkAction();
            Vector3 origin=GunEye,line=aim.normalized;
            var volley=new GunVolley{Pellets=FirearmRules.RepelRays,PelletCap=Gun.PelletCap,Origin=origin,Move=DamageMove.Special,
                PlanetAttack=BeginPlanetAttack(true,line,FirearmRules.RepelCost)};
            GunShotClientRpc(origin,line,(byte)GunModel,(byte)FirearmRound.Beam,false);
            float damage=Gun.Shot.Evaluate(Stats);
            var pushed=new HashSet<AstralEnemy>();
            for(int i=0;i<FirearmRules.RepelRays;i++)
            {
                float across=Mathf.Lerp(-1,1,i/(FirearmRules.RepelRays-1f));
                Vector3 ray=Quaternion.AngleAxis(across*FirearmRules.RepelAngle,Vector3.up)*line;
                var struck=FireBeam(volley,FirearmRound.Beam,origin,ray,damage,FirearmRules.RepelReach);
                if(struck && pushed.Add(struck)) struck.WeaponShove(this,FirearmRules.RepelPush,FirearmRules.RepelPushTime,FirearmRules.RepelMaxBody);
            }
            RepelClientRpc(origin,line);
            if(GunAmmo.Value<=0) StartGunReload();
        }
        [ClientRpc] void RepelClientRpc(Vector3 origin,Vector3 direction)
        {
            BowVfx.Repel(origin,direction,FirearmRules.RepelReach,FirearmRules.RepelAngle,RoundTint(FirearmRound.Beam));
            if(IsOwner && orbitCamera && orbitCamera.Target==transform) orbitCamera.Shake(.16f,.2f,-direction);
        }
    }
}
