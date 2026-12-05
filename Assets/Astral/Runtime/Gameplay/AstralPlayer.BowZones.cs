using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Arrow hail on the ground: a circle (II Созвездный град), a strip across the aim that keeps slowing (III Заграждение)
    // and a drifting circle that follows the nearest enemies (III Просвет). Waves and damage are server state.
    public sealed partial class AstralPlayer
    {
        sealed class BowZone
        {
            public int Id,WavesLeft;
            public BowZoneKind Kind;
            public Vector3 Point,Facing;
            public float NextWave,Ends;
            public PlanetAttack PlanetAttack;
            public readonly HashSet<AstralEnemy> Slowed=new HashSet<AstralEnemy>();
        }
        readonly List<BowZone> bowZones=new List<BowZone>();
        int bowZoneSerial;

        [ServerRpc] void BowZoneServerRpc(Vector3 point,Vector3 facing)
        {
            var stage=BowNode.Value;
            if(!PlanetFinite(point) || !PlanetFinite(facing) || !BowRules.Zoned(stage)) return;
            if(stage==BowStage.Hail && (GunAmmo.Value<BowRules.HailArrows || GunReloading)) return;
            if(!SpendBowSpecial(stage)) return;
            if(stage==BowStage.Hail) { GunAmmo.Value-=BowRules.HailArrows;if(GunAmmo.Value<=0) StartGunReload(); }
            facing=Vector3.ProjectOnPlane(facing,Vector3.up);facing=facing.sqrMagnitude>.01f ? facing.normalized : transform.forward;
            point=ImprintClamp(transform.position,point,BowRules.ZoneReach);
            var kind=BowRules.Zone(stage);
            var zone=new BowZone{Id=++bowZoneSerial,Kind=kind,Point=point,Facing=facing,NextWave=Time.time+BowRules.ZoneDelay,
                PlanetAttack=BeginPlanetAttack(true,point-transform.position,BowRules.SpecialCost(stage))};
            if(kind==BowZoneKind.Glade) { zone.WavesLeft=Mathf.RoundToInt(BowRules.GladeTime/BowRules.GladeStep);zone.Ends=zone.NextWave+BowRules.GladeTime; }
            else
            {
                zone.WavesLeft=BowRules.ZoneWaves;
                zone.Ends=zone.NextWave+BowRules.ZoneWaves*BowRules.WaveStep+(kind==BowZoneKind.Barrier ? BowRules.BarrierLinger : 0);
            }
            bowZones.Add(zone);
            BowZoneClientRpc(zone.Id,kind,point,facing,zone.Ends-Time.time);
        }

        void TickBow()
        {
            bool running=RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);
            if(chaseMarker!=null)
            {
                if(!running || !HasBow || BowNode.Value!=BowStage.Chase || Health.Value<=0) ClearChaseMarks();
                else for(int i=ChaseMarks.Count-1;i>=0;i--)
                    if(!TryResolveMark(ChaseMarks[i],out _)) ChaseMarks.RemoveAt(i);
            }
            for(int i=bowZones.Count-1;i>=0;i--) if(!running || !TickBowZone(bowZones[i])) bowZones.RemoveAt(i);
            if(WellShots.Value>0 && (!HasBow || CombatTime>=WellEnds.Value)) WellShots.Value=0;
            if(BowDrawn.Value && (!HasBow || Health.Value<=0)) { BowDrawn.Value=false;bowServerDraw=-1; }
        }
        bool TickBowZone(BowZone zone)
        {
            if(zone.Kind==BowZoneKind.Glade) MoveGlade(zone);
            if(zone.WavesLeft>0 && Time.time>=zone.NextWave)
            {
                zone.WavesLeft--;zone.NextWave+=zone.Kind==BowZoneKind.Glade ? BowRules.GladeStep : BowRules.WaveStep;
                float damage=(zone.Kind==BowZoneKind.Glade ? BowRules.GladeWave : BowRules.HailWave).Evaluate(Stats);
                bool any=false;
                foreach(var enemy in AstralEnemy.Snapshot)
                    if(enemy && enemy.IsSpawned && enemy.Health.Value>0 && InBowZone(zone,enemy,out var contact))
                        any|=enemy.TakeWeaponDamage(damage,this,DamageMove.Rain,zone.Point+Vector3.up*3,zone.PlanetAttack,contact)>0;
                BowWaveClientRpc(zone.Id,zone.Point,any);
            }
            // The strip stays on the ground and slows everyone who crosses it, once each.
            if(zone.Kind==BowZoneKind.Barrier && zone.WavesLeft==0)
                foreach(var enemy in AstralEnemy.Snapshot)
                    if(enemy && enemy.IsSpawned && enemy.Health.Value>0 && !zone.Slowed.Contains(enemy) && InBowZone(zone,enemy,out _))
                    { zone.Slowed.Add(enemy);enemy.ApplySlow(BowRules.BarrierSlow,BowRules.BarrierSlowTime); }
            return Time.time<zone.Ends;
        }
        static bool InBowZone(BowZone zone,AstralEnemy enemy,out Vector3 contact)
        {
            if(zone.Kind!=BowZoneKind.Barrier)
                return enemy.TryBodyArea(zone.Point+Vector3.up*1.2f,zone.Point+Vector3.up*2.2f,zone.Kind==BowZoneKind.Glade ? BowRules.GladeRadius : BowRules.HailRadius,3,out contact,out _);
            Vector3 half=Vector3.Cross(Vector3.up,zone.Facing)*(BowRules.BarrierLength*.5f);
            // Two heights: walkers and low flyers.
            return enemy.TryBodySegment(zone.Point-half+Vector3.up*.9f,zone.Point+half+Vector3.up*.9f,BowRules.BarrierWidth*.5f,out contact) ||
                enemy.TryBodySegment(zone.Point-half+Vector3.up*2.4f,zone.Point+half+Vector3.up*2.4f,BowRules.BarrierWidth*.5f,out contact);
        }
        void MoveGlade(BowZone zone)
        {
            Vector3 best=default;float nearest=BowRules.GladeSeek;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                Vector3 offset=Vector3.ProjectOnPlane(enemy.ClosestDamageCenter(zone.Point)-zone.Point,Vector3.up);
                if(offset.magnitude<nearest) { nearest=offset.magnitude;best=offset; }
            }
            if(nearest<BowRules.GladeSeek)
                zone.Point=ImprintGround(zone.Point+Vector3.ClampMagnitude(best,BowRules.GladeSpeed*Time.deltaTime),zone.Point.y);
        }

        [ClientRpc] void BowZoneClientRpc(int id,BowZoneKind kind,Vector3 point,Vector3 facing,float life)
        {
            GameplayAudio.Play(GameSound.Pulse,NetworkObjectId,point,IsOwner,.8f);
            if(heroVisual) heroVisual.BowLoose(1);
            BowZoneVfx.Open(this,id,kind,point,facing,life,RoundTint(FirearmRound.Arrow));
        }
        [ClientRpc] void BowWaveClientRpc(int id,Vector3 point,bool hit)
        {
            BowZoneVfx.Wave(this,id,point);
            GameplayAudio.Play(hit ? GameSound.Hit : GameSound.Miss,NetworkObjectId,point,IsOwner,.7f);
        }
    }
}
