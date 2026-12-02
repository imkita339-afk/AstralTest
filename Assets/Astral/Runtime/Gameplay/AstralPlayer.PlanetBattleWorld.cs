using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        enum PlanetAreaType : byte { Venus, Moon, Pluto, Magma, Accretion, Trail }

        sealed class BattleArea
        {
            public BattlePlanet Source;
            public PlanetAreaType Type;
            public Vector3 Point,End;
            public float Radius,Ends,Next,Spent,AidUntil,EdgeRadius;
            public int Step,Visual,EdgeItem,EdgeVisual;
            public HashSet<ulong> Inside;
            public bool Removed;
        }

        sealed class BattleTether
        {
            public BattlePlanet Source;
            public AstralEnemy A,B;
            public float Ends,Next;
            public int Visual;
            public bool Pull;
        }

        sealed class BattleShard
        {
            public BattlePlanet Source;
            public Vector3 Position,Direction;
            public float Speed,Remaining,LastTick;
            public AstralEnemy Exclude;
            public int Visual;
            public bool GivesAid;
        }

        sealed class BattleChain
        {
            public BattlePlanet Source;
            public Vector3 Point;
            public int Left;
            public float Next,Interval;
            public readonly HashSet<ulong> Struck=new HashSet<ulong>();
        }

        sealed class SulfurBurn
        {
            public BattlePlanet Source;
            public BattleArea Area;
            public AstralEnemy Target;
            public int Left;
            public float Next;
        }

        readonly List<BattleArea> battleAreas=new List<BattleArea>();
        readonly List<BattleTether> battleTethers=new List<BattleTether>();
        readonly List<BattleShard> battleShards=new List<BattleShard>();
        readonly List<BattleChain> battleChains=new List<BattleChain>();
        readonly List<SulfurBurn> sulfurBurns=new List<SulfurBurn>();
        readonly List<float> sulfurHealingTimes=new List<float>(3);
        readonly List<(BattlePlanet Source,float At,float Amount)> battleRegeneration=new List<(BattlePlanet,float,float)>();
        float nextBattleBoundaryPoll;

        BattleArea AddBattleArea(BattlePlanet state,Vector3 point,float radius,float duration,PlanetAreaType type)
        {
            var area=new BattleArea{Source=state,Type=type,Point=point,Radius=radius,Ends=Time.time+duration,Next=Time.time};
            battleAreas.Add(area);
            return area;
        }

        void RemoveBattleArea(BattleArea area)
        {
            if(area==null || area.Removed) return;
            area.Removed=true;
            StopBattleCue(area.Visual);
            StopBattleCue(area.EdgeVisual);
        }

        BattleArea VenusArea(int item,float radius)
        {
            for(int i=0;i<battleAreas.Count;i++)
            {
                var area=battleAreas[i];
                if(area.Type==PlanetAreaType.Venus && area.Source.Item.InstanceId==item && !area.Removed)
                {
                    area.Point=PlanetFloor(transform.position);area.Radius=radius;
                    return area;
                }
            }
            var state=ActivePlanet(item);
            return state==null ? null : AddBattleArea(state,PlanetFloor(transform.position),radius,float.PositiveInfinity,PlanetAreaType.Venus);
        }

        void TickBattleWorld()
        {
            float now=Time.time;
            bool poll=now>=nextBattleBoundaryPoll;
            if(poll) nextBattleBoundaryPoll=now+.10f;
            for(int i=battleAreas.Count-1;i>=0;i--)
            {
                var area=battleAreas[i];
                if(!BattleAreaActive(area))
                {
                    RemoveBattleArea(area);
                    battleAreas.RemoveAt(i);continue;
                }
                if(area.Type==PlanetAreaType.Venus) area.Point=PlanetFloor(transform.position);
                if(poll && IsPersistentArea(area.Type)) TickLimen(area);
                if(area.Type==PlanetAreaType.Magma) TickMagma(area,now);
                else if(area.Type==PlanetAreaType.Accretion && now>=area.Next) TickAccretion(area,now);
            }
            TickBattleTethers(now);
            TickBattleShards(now);
            TickBattleChains(now);
            TickSulfur(now);
            for(int i=battleRegeneration.Count-1;i>=0;i--)
            {
                var heal=battleRegeneration[i];
                if(!BattleStateActive(heal.Source)) { battleRegeneration.RemoveAt(i);continue; }
                if(now<heal.At) continue;
                PlanetHeal(heal.Source,this,heal.Amount);
                battleRegeneration.RemoveAt(i);
            }
        }

        bool BattleStateActive(BattlePlanet state) => state!=null && state.Active && ActivePlanet(state.Item.InstanceId)==state;
        bool BattleAreaActive(BattleArea area) =>
            area!=null && !area.Removed && area.Ends+.0001f>=Time.time && BattleStateActive(area.Source);
        static bool IsPersistentArea(PlanetAreaType type) => type==PlanetAreaType.Venus || type==PlanetAreaType.Moon ||
            type==PlanetAreaType.Pluto || type==PlanetAreaType.Magma;

        void ClearBattleWorld()
        {
            foreach(var area in battleAreas) RemoveBattleArea(area);
            foreach(var tether in battleTethers) StopBattleCue(tether.Visual);
            foreach(var shard in battleShards) StopBattleCue(shard.Visual);
            battleAreas.Clear();battleTethers.Clear();battleShards.Clear();battleChains.Clear();sulfurBurns.Clear();
            battleRegeneration.Clear();sulfurHealingTimes.Clear();nativePlanetHits.Clear();
            nextBattleBoundaryPoll=0;
        }

        void ClearInactiveBattleEffects()
        {
            if(battleAreas.Count+battleTethers.Count+battleShards.Count+battleChains.Count+sulfurBurns.Count+nativePlanetHits.Count>0)
                ClearBattleWorld();
            ClearPlanetBuffValues();
        }

        void TickMagma(BattleArea area,float now)
        {
            while(area.Step<3 && now>=area.Next)
            {
                area.Next+=.66f;area.Step++;
                BattleAreaHit(area.Source,area.Point,area.Radius,area:area);
            }
            if(now>=area.AidUntil && CoversPoint(area,transform.position))
            {
                if(area.Spent>=2) return;
                area.Spent++;
                area.AidUntil=now+1;
                HealFromPlanet(area.Source,this,.15f,1);
            }
        }

        void TickAccretion(BattleArea area,float now)
        {
            area.Next=now+.27f;
            if(area.Step++==0)
            {
                foreach(var enemy in AstralEnemy.Snapshot)
                    if(CoversEnemy(area.Point,area.Radius,enemy,out _)) PullBattleEnemy(area.Source,enemy,area.Point,1.35f,.26f);
                return;
            }
            BattleCue(area.Source,PlanetCueShape.Collapse,area.Point,Vector3.zero,area.Radius,.77f);
            BattleAreaHit(area.Source,area.Point,area.Radius);
            RemoveBattleArea(area);
        }

        void AddPlanetRegen(BattlePlanet state,float total)
        {
            battleRegeneration.Add((state,Time.time+1,total*.5f));
            battleRegeneration.Add((state,Time.time+2,total*.5f));
        }

        float PlanetStrike(BattlePlanet state,AstralEnemy enemy,float factor=1,bool projectile=false,BattleArea area=null,float? damageSnapshot=null)
        {
            if(!BattleStateActive(state) || !PlanetAlive(enemy)) return 0;
            ulong id=enemy.NetworkObjectId;
            Vector3 point=enemy.ClosestDamageCenter(transform.position);
            float damage=(damageSnapshot ?? state.Damage.Evaluate(Stats))*factor;
            float dealt=enemy.TakeDamage(damage,this,state.Credit);
            if(dealt<=0) return 0;
            if(state.Kind!=PlanetKind.Gemini && state.Kind!=PlanetKind.Poltergeist && state.Kind!=PlanetKind.Lentis && state.Kind!=PlanetKind.Limen)
                nativePlanetHits.Add(new NativePlanetHit(state.Item.InstanceId,enemy,id,point,projectile,area));
            return dealt;
        }

        bool CoversEnemy(Vector3 origin,float radius,AstralEnemy enemy,out Vector3 contact)
        {
            contact=default;
            if(!PlanetAlive(enemy)) return false;
            if(enemy.HasDistributedBody) return TryDistributedPlanetArea(enemy,origin,radius,.65f,out contact);
            Vector3 offset=enemy.transform.position-origin;float y=offset.y;offset.y=0;
            if(Mathf.Abs(y)>3 || offset.sqrMagnitude>radius*radius) return false;
            contact=enemy.CombatCenter;
            return !Physics.Linecast(origin+Vector3.up*.62f,contact,PlanetWorldMask,QueryTriggerInteraction.Ignore);
        }

        static bool CoversPoint(BattleArea area, Vector3 point)
        {
            Vector3 delta=point-area.Point;
            return Mathf.Abs(delta.y)<2.6f && delta.x*delta.x+delta.z*delta.z<=area.Radius*area.Radius;
        }

        int BattleAreaHit(BattlePlanet state,Vector3 origin,float radius,float slow=0,float slowTime=0,BattleArea area=null)
        {
            int hit=0;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!CoversEnemy(origin,radius,enemy,out _)) continue;
                if(slow>0) enemy.ApplyPlanetSlow(this,state.Item.InstanceId,planetEpoch,PlanetSlow(state.Item.InstanceId,slow),slowTime);
                if(PlanetStrike(state,enemy,area:area)>0) hit++;
            }
            return hit;
        }

        void BattleConeHit(BattlePlanet state,Vector3 origin,Vector3 forward,float length,float angle,float scale,
            AstralEnemy primary=null,float knockback=0)
        {
            float minimumDot=Mathf.Cos(angle*Mathf.Deg2Rad);
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!PlanetAlive(enemy)) continue;
                if(enemy!=primary)
                {
                    if(!TryPlanetTargetPoint(enemy,origin,out var point,out _)) continue;
                    Vector3 delta=point-origin;
                    if(Mathf.Abs(delta.y)>2.7f) continue;
                    delta.y=0;
                    if(delta.sqrMagnitude>length*length || Vector3.Dot(delta.normalized,forward)<minimumDot) continue;
                }
                if(PlanetStrike(state,enemy,scale)>0 && knockback>0 && PlanetAlive(enemy))
                    enemy.ApplyPlanetKnockback(this,state.Item.InstanceId,planetEpoch,enemy.transform.position-forward,knockback,.25f);
            }
        }

        void BattleLineHit(BattlePlanet state,Vector3 from,Vector3 to,float halfWidth)
        {
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!PlanetAlive(enemy)) continue;
                var point=enemy.ClosestDamageCenter(from);
                Vector3 segment=to-from;
                if(segment.sqrMagnitude<.01f) continue;
                Vector3 offset=point-from;offset.y=0;
                Vector3 flat=segment;flat.y=0;
                if(flat.sqrMagnitude<.01f) continue;
                float t=Mathf.Clamp01(Vector3.Dot(offset,flat)/flat.sqrMagnitude);
                Vector3 near=from+segment*t;
                if(Mathf.Abs(point.y-near.y)>2.8f ||
                    (offset-flat*t).sqrMagnitude>halfWidth*halfWidth ||
                    !TryPlanetTargetPoint(enemy,near+Vector3.up*.33f,out _,out _)) continue;
                if(PlanetStrike(state,enemy)>0 && state.Kind==PlanetKind.Cauda)
                    BattleCue(state,PlanetCueShape.Ember,point,Vector3.zero,.36f,.42f);
            }
        }

        static Vector3 ClipPlanetLine(Vector3 origin,Vector3 direction,float length)
        {
            Vector3 probe=origin+Vector3.up*.35f;
            if(EnemyHazards.TryWall(probe,direction,length,.12f,out var obstruction))
                length=Mathf.Max(0,obstruction.distance-.08f);
            return origin+direction*length;
        }

        static bool PlanetCrossesTrail(Vector3 from,Vector3 to,Vector3 left,Vector3 right)
        {
            Vector2 a=new Vector2(from.x,from.z),b=new Vector2(to.x,to.z),c=new Vector2(left.x,left.z),d=new Vector2(right.x,right.z);
            if((a-b).sqrMagnitude<.16f || Mathf.Abs(from.y-left.y)>2.1f && Mathf.Abs(to.y-right.y)>2.1f) return false;
            float cross=Cross(b-a,d-c);
            if(Mathf.Abs(cross)>.0001f)
            {
                float t=Cross(c-a,d-c)/cross,u=Cross(c-a,b-a)/cross;
                if(t>=0 && t<=1 && u>=0 && u<=1) return true;
            }
            return Mathf.Min(Mathf.Min(PointSegment(a,c,d),PointSegment(b,c,d)),
                Mathf.Min(PointSegment(c,a,b),PointSegment(d,a,b)))<=.52f*.52f;
        }

        static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;

        static float PointSegment(Vector2 point,Vector2 a,Vector2 b)
        {
            Vector2 edge=b-a;
            return (point-(a+edge*Mathf.Clamp01(Vector2.Dot(point-a,edge)/Mathf.Max(.0001f,edge.sqrMagnitude)))).sqrMagnitude;
        }

        AstralEnemy FindBattleTarget(Vector3 from,float radius,AstralEnemy exclude=null,HashSet<ulong> struck=null)
        {
            AstralEnemy best=null;
            float limit=radius*radius;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!PlanetAlive(enemy) || enemy==exclude || struck!=null && struck.Contains(enemy.NetworkObjectId) ||
                    !TryPlanetTargetPoint(enemy,from,out var point,out _)) continue;
                float distance=(point-from).sqrMagnitude;
                if(distance>limit) continue;
                limit=distance;best=enemy;
            }
            return best;
        }

        void StartBattleShard(BattlePlanet state,Vector3 point,Vector3 direction,float length,float speed,AstralEnemy exclude,bool aid=false)
        {
            if(battleShards.Count>=24) return;
            direction=direction.normalized;
            if(direction.sqrMagnitude<.001f) return;
            if(EnemyHazards.TryWall(point,direction,length,.10f,out var wall)) length=Mathf.Min(length,wall.distance);
            if(length<.1f) return;
            var shard=new BattleShard{Source=state,Position=point,Direction=direction,Speed=speed,Remaining=length,
                LastTick=Time.time,Exclude=exclude,GivesAid=aid};
            shard.Visual=BattleCue(state,PlanetCueShape.Shard,point,point+direction*length,.37f,length/speed);
            battleShards.Add(shard);
        }

        void TickBattleShards(float now)
        {
            for(int i=battleShards.Count-1;i>=0;i--)
            {
                var shot=battleShards[i];
                if(!BattleStateActive(shot.Source)) { Finish();continue; }
                float length=Mathf.Min(shot.Remaining,Mathf.Max(0,now-shot.LastTick)*shot.Speed);
                shot.LastTick=now;
                if(length<=0) continue;
                bool blocked=EnemyHazards.TryWall(shot.Position,shot.Direction,length,.1f,out var wall);
                if(blocked) length=Mathf.Min(length,wall.distance);
                Vector3 end=shot.Position+shot.Direction*length;
                AstralEnemy victim=null;
                float earliest=length+.001f;
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!PlanetAlive(enemy) || enemy==shot.Exclude ||
                        !TryPlanetTargetPoint(enemy,shot.Position,out var point,out _)) continue;
                    float radius=enemy.HasDistributedBody ? enemy.SlimeClotRadius : Mathf.Clamp(enemy.Spec.BodySize*.45f,.34f,1.1f);
                    Vector3 delta=point-shot.Position;
                    float along=Vector3.Dot(delta,shot.Direction);
                    float quadratic=radius*radius-(delta-shot.Direction*along).sqrMagnitude;
                    if(quadratic<0 || along+radius<0) continue;
                    float t=Mathf.Max(0,along-Mathf.Sqrt(quadratic));
                    if(t>length || t>=earliest) continue;
                    earliest=t;victim=enemy;
                }
                if(victim)
                {
                    Vector3 point=shot.Position+shot.Direction*earliest;
                    Finish();
                    if(PlanetStrike(shot.Source,victim,projectile:true)>0)
                    {
                        BattleCue(shot.Source,PlanetCueShape.Glint,point,Vector3.zero,.63f,.44f);
                        if(shot.GivesAid) HealFromPlanet(shot.Source,this,.25f,2);
                    }
                    continue;
                }
                shot.Position=end;shot.Remaining-=length;
                if(blocked || shot.Remaining<=.001f) Finish();
                void Finish() { StopBattleCue(shot.Visual);battleShards.RemoveAt(i); }
            }
        }

        void StartBattleChain(BattlePlanet state,PlanetWeaponImpact hit)
        {
            var chain=new BattleChain{Source=state,Point=hit.Point,Left=state.ChainLength-1,
                Interval=Mathf.Max(.12f,.32f-.012f*Stats.Reson)};
            chain.Next=Time.time+chain.Interval;
            chain.Struck.Add(hit.Target);
            BattleCue(state,PlanetCueShape.Arc,hit.Attack.Origin+Vector3.up,hit.Point,.29f,.42f);
            PlanetStrike(state,hit.Enemy);
            if(chain.Left>0) battleChains.Add(chain);
        }

        void TickBattleChains(float now)
        {
            for(int i=battleChains.Count-1;i>=0;i--)
            {
                var chain=battleChains[i];
                if(!BattleStateActive(chain.Source)) { battleChains.RemoveAt(i);continue; }
                if(now<chain.Next) continue;
                var next=FindBattleTarget(chain.Point,4,struck:chain.Struck);
                if(!next) { battleChains.RemoveAt(i);continue; }
                var point=PlanetTargetPoint(next,chain.Point);
                BattleCue(chain.Source,PlanetCueShape.Arc,chain.Point,point,.36f,.46f);
                chain.Struck.Add(next.NetworkObjectId);
                PlanetStrike(chain.Source,next);
                chain.Point=point;chain.Next=now+chain.Interval;
                if(--chain.Left<=0) battleChains.RemoveAt(i);
            }
        }

        bool HasBattleTether(BattlePlanet state)
        {
            foreach(var tether in battleTethers) if(tether.Source==state) return true;
            return false;
        }

        void AddBattleTether(BattlePlanet state,AstralEnemy a,AstralEnemy b,float duration,bool pull)
        {
            var tether=new BattleTether{Source=state,A=a,B=b,Ends=Time.time+duration,Pull=pull};
            tether.Visual=BattleCue(state,PlanetCueShape.Tether,a.CombatCenter,b.CombatCenter,.22f,duration,
                fromEnemy:a.NetworkObjectId,toEnemy:b.NetworkObjectId);
            battleTethers.Add(tether);
        }

        void TickBattleTethers(float now)
        {
            for(int i=battleTethers.Count-1;i>=0;i--)
            {
                var tether=battleTethers[i];
                if(!BattleStateActive(tether.Source) || !PlanetAlive(tether.A) || !PlanetAlive(tether.B) || now>=tether.Ends)
                { End();continue; }
                if(now<tether.Next) continue;
                tether.Next=now+.10f;
                Vector3 a=tether.A.CombatCenter,b=tether.B.CombatCenter;
                if(Physics.Linecast(a,b,PlanetWorldMask,QueryTriggerInteraction.Ignore)) continue;
                if((a-b).sqrMagnitude<=4)
                {
                    End();
                    BattleCue(tether.Source,PlanetCueShape.Arc,a,b,.56f,.59f);
                    PlanetStrike(tether.Source,tether.A);PlanetStrike(tether.Source,tether.B);
                    if(tether.Pull) HealFromPlanet(tether.Source,this,.25f,2);
                    else GivePlanetTempo(tether.Source,.015f,.25f,2);
                }
                else if(tether.Pull)
                {
                    float distance=(2+.2f*Stats.Reson)*.14f;
                    PullBattleEnemy(tether.Source,tether.A,b,distance,.14f);
                    PullBattleEnemy(tether.Source,tether.B,a,distance,.14f);
                }
                void End() { StopBattleCue(tether.Visual);battleTethers.RemoveAt(i); }
            }
        }

        void PullBattleEnemy(BattlePlanet state,AstralEnemy enemy,Vector3 toward,float distance,float time)
        {
            if(PlanetAlive(enemy) && !enemy.Boss.Value && !enemy.IsBoss)
                enemy.ApplyPlanetKnockback(this,state.Item.InstanceId,planetEpoch,toward,-distance,time);
        }

        void TrySulfur(BattlePlanet state,PlanetWeaponImpact hit)
        {
            if(!PlanetAlive(hit.Enemy)) return;
            foreach(var burn in sulfurBurns) if(burn.Source==state && burn.Target==hit.Enemy) return;
            foreach(var area in battleAreas)
            {
                if(!BattleAreaActive(area) || !IsPersistentArea(area.Type) ||
                    !CoversEnemy(area.Point,area.Radius,hit.Enemy,out _)) continue;
                sulfurBurns.Add(new SulfurBurn{Source=state,Area=area,Target=hit.Enemy,Left=3,Next=Time.time+1});
                BattleCue(state,PlanetCueShape.Motes,hit.Point,Vector3.zero,.58f,1,fromEnemy:hit.Target);
                return;
            }
        }

        void TickSulfur(float now)
        {
            sulfurHealingTimes.RemoveAll(time=>now-time>=8);
            for(int i=sulfurBurns.Count-1;i>=0;i--)
            {
                var burn=sulfurBurns[i];
                if(!BattleStateActive(burn.Source) || !PlanetAlive(burn.Target)) { sulfurBurns.RemoveAt(i);continue; }
                if(now<burn.Next) continue;
                Vector3 point=burn.Target.CombatCenter;
                if(PlanetStrike(burn.Source,burn.Target)>0)
                {
                    BattleCue(burn.Source,PlanetCueShape.Ember,point,Vector3.zero,.46f,.48f);
                    if(sulfurHealingTimes.Count<3 &&
                        (sulfurHealingTimes.Count==0 || now-sulfurHealingTimes[sulfurHealingTimes.Count-1]>=.99f) &&
                        BattleAreaActive(burn.Area) && CoversPoint(burn.Area,transform.position) && Health.Value<MaxHealth)
                    {
                        sulfurHealingTimes.Add(now);
                        HealFromPlanet(burn.Source,this,.15f,1);
                    }
                }
                burn.Next=now+1;
                if(--burn.Left==0) sulfurBurns.RemoveAt(i);
            }
        }
    }
}
