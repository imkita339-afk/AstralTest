using System;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        readonly Vector3[] lashSegments=new Vector3[10];

        void TickImprint()
        {
            if(!HasImprint || !CanUseImprint)
            {
                if(ImprintSummons.Count>0 || Lash.Value.Side!=0) ResetImprint();
                return;
            }
            double now=CombatTime;
            TickLash(now);
            if(ImprintSummons.Count==0 || now<nextSummonThink) return;
            float dt=Mathf.Clamp((float)(now-lastSummonThink),0,.14f);
            lastSummonThink=now; nextSummonThink=now+.045;
            var world=SectorWorld.Instance;
            int room=world.RoomAt(transform.position);
            var run=RunDirector.Instance;
            if(run.ActiveEncounters.Value!=0 && summonRoom==run.ActiveRoom.Value && room!=summonRoom) return;
            if(room>=0 && room!=summonRoom && world.InsideSeals(room,transform.position))
            {
                GatherImprintInRoom(room,transform.position);
                return;
            }
            if(now>=marksUntil) whipTargets.Clear();
            if(ImprintNode.Value==ImprintKind.ViseWarden) { TickVise(now,dt); return; }
            for(int i=0;i<ImprintSummons.Count;i++)
            {
                var old=ImprintSummons[i]; var unit=old;
                TickSummon(ref unit,i,now,dt);
                if(!unit.Equals(old)) ImprintSummons[i]=unit;
            }
        }

        void TickLash(double now)
        {
            var lash=Lash.Value;
            if(lash.Side==0 || lastSweep>=ImprintMotion.ContactEnd) return;
            float end=Mathf.Min(ImprintMotion.ContactEnd,(float)(now-lash.Started)/lash.Duration);
            var feet=transform.position;
            var socket=ImprintSpec.Handle(ImprintNode.Value).Socket;
            while(lastSweep<end)
            {
                lastSweep=Mathf.Min(lastSweep+.018f,end);
                for(int j=0;j<lashSegments.Length;j++)
                    lashSegments[j]=ImprintMotion.Rope(feet,lash,lastSweep,j/(float)(lashSegments.Length-1),socket);
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!Living(enemy) || struckByLash.Contains(enemy.NetworkObjectId)) continue;
                    for(int j=1;j<lashSegments.Length;j++)
                    {
                        if(!enemy.TryBodySegment(lashSegments[j-1],lashSegments[j],.30f,out var body,null,feet+Vector3.up)) continue;
                        bool first=struckByLash.Count==0;
                        if(first) whipTargets.Clear();
                        struckByLash.Add(enemy.NetworkObjectId);
                        whipTargets.Add(enemy); marksUntil=now+ImprintSpec.OrderSeconds;
                        Vector3 touch=PlanetSurfaceContact(enemy,lashSegments[j-1],.30f,out _);
                        ulong id=enemy.NetworkObjectId;
                        enemy.TakeWeaponDamage(SealFormula.Evaluate(Stats),this,DamageMove.Whip,feet,lashAttack,body);
                        WhipContactClientRpc(id,body,touch,lash.Aim,first);
                        break;
                    }
                }
            }
        }

        static bool Living(AstralEnemy e) => e && e.IsSpawned && e.Health.Value>0;
        AstralEnemy Quarry(Vector3 origin,float range,bool marked,bool requireSight,out Vector3 contact)
        {
            var eye=origin+Vector3.up*.83f;
            AstralEnemy best=null; contact=default; float nearest=float.PositiveInfinity;
            var enemies=AstralEnemy.Snapshot;
            int count=marked ? whipTargets.Count : enemies.Length;
            for(int i=0;i<count;i++)
            {
                var candidate=marked ? whipTargets[i] : enemies[i];
                if(!Living(candidate)) continue;
                Vector3 p;
                if(requireSight)
                {
                    if(!candidate.SummonContact(eye,range,out p)) continue;
                }
                else if(!candidate.NearestBody(eye,out p,out float skin) || (p-eye).sqrMagnitude>(range+skin)*(range+skin)) continue;
                float distance=(p-eye).sqrMagnitude;
                if(distance>=nearest) continue;
                nearest=distance; best=candidate; contact=p;
            }
            return best;
        }

        void TickSummon(ref ImprintSummon unit,int slot,double now,float dt)
        {
            bool sentry=ImprintForms.Sentry(unit.Kind);
            if(unit.Action!=SummonAction.Rest && AdvanceSummon(ref unit,slot,now)) return;
            var spec=ImprintSpec;
            float range=sentry ? spec.SentryRange : spec.BiteRange;
            bool canMove=!sentry || unit.Kind==ImprintKind.Bastion;
            var target=Quarry(unit.Position,canMove ? spec.OrderRange*2.7f : range,true,!canMove,out var contact);
            if(!target) target=Quarry(unit.Position,sentry ? range : spec.HuntRadius,false,true,out contact);
            bool inReach=target && target.SummonContact(unit.Position+Vector3.up*.83f,range,out _);
            if(unit.Kind==ImprintKind.Bastion && !inReach)
            {
                if(!target) target=Quarry(transform.position,spec.SentryRange*1.6f,false,false,out contact);
                if(now>=nextHop) TryBastionHop(ref unit,target,contact,now);
                return;
            }
            if(!sentry && !inReach)
            {
                var goal=target ? contact : transform.position-transform.forward*1.55f;
                Vector3 toward=FlatFacing(unit.Position,goal,unit.Facing);
                if(slot>0) goal+=Vector3.Cross(Vector3.up,toward)*(slot==1 ? -.88f : .88f);
                MoveSummon(ref unit,slot,goal,spec.HuntSpeed*dt,target ? .36f : .22f,now);
                return;
            }
            if(!inReach) return;
            if(sentry && !AimSentry(ref unit,contact,dt)) return;
            if(!sentry) unit.Facing=FlatFacing(unit.Position,contact,unit.Facing);
            if(now<nextSummonStrike[slot]) return;
            unit.Action=sentry ? SummonAction.Fire : SummonAction.Bite;
            unit.ActAt=now; unit.From=unit.Position; unit.To=contact; committedTarget[slot]=target;
            if(!sentry)
            {
                target.NearestBody(unit.Position+Vector3.up*ImprintJawHeight(unit.Kind),out contact,out float skin);
                float distance=Vector3.ProjectOnPlane(contact-unit.Position,Vector3.up).magnitude;
                Vector3 end=unit.Position+unit.Facing*Mathf.Clamp(distance-skin-ImprintSnout(unit.Kind),0,1.08f);
                unit.To=ClearStep(unit.Position,end);
                unit.Lift=Mathf.Clamp(contact.y-unit.To.y-ImprintJawHeight(unit.Kind)-skin*.32f,.22f,1.34f);
            }
            nextSummonStrike[slot]=now+Math.Max(ImprintMotion.BiteEnd+.06,spec.AttackInterval/(1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint));
        }

        bool AdvanceSummon(ref ImprintSummon unit,int slot,double now)
        {
            float age=(float)(now-unit.ActAt);
            if(unit.Action==SummonAction.Hop)
            {
                unit.Position=ImprintMotion.Hop(unit.From,unit.To,age);
                if(age<ImprintMotion.HopEnd) return true;
            }
            else
            {
                bool bite=unit.Action==SummonAction.Bite;
                if(bite) unit.Position=ImprintMotion.Pounce(unit,age);
                if(age>=(bite ? ImprintMotion.BiteAt : ImprintMotion.FireAt) && committedTarget[slot])
                {
                    var target=committedTarget[slot]; committedTarget[slot]=null;
                    Vector3 origin=bite ? unit.Position+Vector3.up*ImprintJawHeight(unit.Kind) : ImprintMuzzle(unit);
                    Vector3 end=bite ? origin+unit.Facing*(ImprintSnout(unit.Kind)+.20f) : unit.To;
                    // The aim is committed at wind-up. A dodging target can leave the bite or the shot.
                    Vector3 contact=end;
                    if(!bite && Physics.Linecast(origin,end,out var wall,ImprintWorldMask,QueryTriggerInteraction.Ignore)) end=wall.point;
                    bool hit=Living(target) && target.TryBodySegment(origin,end,bite ? .34f : .32f,out contact,null,origin);
                    Vector3 effect=end;
                    if(hit)
                    {
                        target.NearestBody(origin,out _,out float surface);
                        effect=Vector3.MoveTowards(contact,origin,surface);
                        target.TakeWeaponDamage(SummonFormula(unit.Kind).Evaluate(Stats),this,DamageMove.Summon,origin,BeginPlanetAttack(false,unit.Facing),contact);
                    }
                    unit.StruckAt=now;
                    SummonHitClientRpc(unit.Kind,origin,effect,false,hit);
                }
                if(age<(bite ? ImprintMotion.BiteEnd : ImprintMotion.FireEnd)) return true;
            }
            unit.Action=SummonAction.Rest;
            return false;
        }
        internal static float ImprintJawHeight(ImprintKind kind) => kind switch
        { ImprintKind.Familiar=>.28f, ImprintKind.PackHound=>.47f, ImprintKind.Packleader=>.72f, _=>.62f };
        // Distances from the grounded rig pivot to the muzzle, measured on the supplied meshes.
        static float ImprintSnout(ImprintKind kind) => kind switch
        { ImprintKind.Familiar=>.27f, ImprintKind.PackHound=>.43f, ImprintKind.Packleader=>.81f, _=>.66f };
        internal static Vector3 ImprintMuzzle(ImprintSummon unit) => unit.Position+
            Vector3.up*(unit.Kind==ImprintKind.Bastion ? 1.15f : .84f)+unit.Facing*.29f;

        static Vector3 ClearStep(Vector3 from,Vector3 to)
        {
            Vector3 delta=Vector3.ProjectOnPlane(to-from,Vector3.up);
            if(delta.sqrMagnitude<.0001f) return from;
            if(Physics.SphereCast(from+Vector3.up*.48f,.23f,delta.normalized,out var wall,delta.magnitude,ImprintWorldMask,QueryTriggerInteraction.Ignore))
                to=from+delta.normalized*Mathf.Max(0,wall.distance-.025f);
            var p=SummonGround(to,from.y);
            return Mathf.Abs(p.y-from.y)<1.1f ? p : from;
        }
        void MoveSummon(ref ImprintSummon unit,int slot,Vector3 goal,float step,float stop,double now)
        {
            Vector3 delta=Vector3.ProjectOnPlane(goal-unit.Position,Vector3.up);
            if(delta.magnitude<=stop) return;
            if(now>=nextRoute[slot] || (routePoint[slot]-unit.Position).sqrMagnitude<.09f)
            {
                routePoint[slot]=SectorWorld.Instance.Route(unit.Position,goal,.35f);
                nextRoute[slot]=now+.25;
            }
            Vector3 route=Vector3.ProjectOnPlane(routePoint[slot]-unit.Position,Vector3.up);
            if(route.sqrMagnitude<.0001f) return;
            var p=ClearStep(unit.Position,unit.Position+route.normalized*Mathf.Min(step,Mathf.Min(route.magnitude,delta.magnitude-stop)));
            if((p-unit.Position).sqrMagnitude<.0001f) return;
            unit.Facing=FlatFacing(unit.Position,p,unit.Facing); unit.Position=p;
        }

        void TryBastionHop(ref ImprintSummon unit,AstralEnemy target,Vector3 contact,double now)
        {
            Vector3 goal=target ? contact : transform.position;
            float preferred=target ? ImprintSpec.SentryRange*.63f : 2f;
            var offset=Vector3.ProjectOnPlane(goal-unit.Position,Vector3.up);
            if(!target && offset.magnitude<5.4f) return;
            nextHop=now+.45;
            Vector3 heading=FlatFacing(unit.Position,goal,unit.Facing);
            bool blocked=target && Physics.Linecast(unit.Position+Vector3.up,contact,ImprintWorldMask,QueryTriggerInteraction.Ignore);
            if(blocked) heading=FlatFacing(unit.Position,SectorWorld.Instance.Route(unit.Position,goal,.63f),heading);
            float step=Mathf.Clamp(offset.magnitude-preferred,2.1f,4.4f);
            for(int i=0;i<5;i++)
            {
                float turn=i==0 ? 0 : (i%2==1 ? 1 : -1)*((i+1)/2)*38;
                Vector3 dest=SummonGround(unit.Position+Quaternion.AngleAxis(turn,Vector3.up)*heading*step,unit.Position.y);
                if(summonRoom>=0 && (RunDirector.Instance.ActiveEncounters.Value & (1<<summonRoom))!=0 && !SectorWorld.Instance.InsideSeals(summonRoom,dest)) continue;
                if(!SummonClear(dest) || !HopClear(unit.Position,dest)) continue;
                unit.Action=SummonAction.Hop; unit.ActAt=now; unit.From=unit.Position; unit.To=dest;
                nextHop=now+ImprintMotion.HopEnd+.46; return;
            }
        }
        static bool HopClear(Vector3 from,Vector3 to)
        {
            Vector3 a=from+Vector3.up*.55f, d=to+Vector3.up*.55f;
            float top=Mathf.Max(a.y,d.y)+1.55f;
            Vector3 b=new Vector3(a.x,top,a.z), c=new Vector3(d.x,top,d.z);
            bool Clear(Vector3 p,Vector3 q) => !Physics.CapsuleCast(p,p+Vector3.up*.65f,.42f,(q-p).normalized,(q-p).magnitude,ImprintWorldMask,QueryTriggerInteraction.Ignore);
            return Clear(a,b) && Clear(b,c) && Clear(c,d);
        }

        static bool AimSentry(ref ImprintSummon unit,Vector3 point,float dt)
        {
            var goal=FlatFacing(unit.Position,point,unit.Facing);
            float angle=Vector3.SignedAngle(unit.Facing,goal,Vector3.up);
            float step=dt*240;
            if(Mathf.Abs(angle)<=step) { unit.Facing=goal; return true; }
            unit.Facing=Quaternion.AngleAxis(Mathf.Sign(angle)*step,Vector3.up)*unit.Facing;
            return false;
        }

        void TickVise(double now,float dt)
        {
            if(ImprintSummons.Count!=2) return;
            var l=ImprintSummons[0]; var r=ImprintSummons[1];
            Vector3 a=ImprintMuzzle(l), b=ImprintMuzzle(r);
            if(l.Action==SummonAction.Vise)
            {
                if(now-l.ActAt<ImprintMotion.FireAt) return;
                Vector3 cross=l.To;
                PlanetAttack attack=BeginPlanetAttack(false,l.Facing);
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!Living(enemy)) continue;
                    if(enemy.TryBodySegment(a,cross,ImprintSpec.WaveWidth,out var body,null,a) || enemy.TryBodySegment(b,cross,ImprintSpec.WaveWidth,out body,null,b))
                        enemy.TakeWeaponDamage(SummonFormula(l.Kind).Evaluate(Stats),this,DamageMove.Summon,a,attack,body);
                }
                l.StruckAt=r.StruckAt=now; l.Action=r.Action=SummonAction.Rest;
                SummonHitClientRpc(l.Kind,a,cross,false,true); SummonHitClientRpc(r.Kind,b,cross,false,true);
            }
            else
            {
                if(now<nextSummonStrike[0]) return;
                var marked=Quarry(l.Position,ImprintSpec.SentryRange,true,true,out var cross);
                if(!marked || !marked.SummonContact(b,ImprintSpec.SentryRange,out _))
                {
                    if(Physics.Linecast(a,b,ImprintWorldMask,QueryTriggerInteraction.Ignore)) return;
                    bool tripped=false;
                    foreach(var enemy in AstralEnemy.Snapshot)
                        if(Living(enemy) && enemy.TryBodySegment(a,b,ImprintSpec.WaveWidth,out _,null,a)) { tripped=true; break; }
                    if(!tripped) return;
                    cross=(a+b)*.5f;
                }
                bool leftReady=AimSentry(ref l,cross,dt);
                bool rightReady=AimSentry(ref r,cross,dt);
                if(leftReady && rightReady)
                {
                    l.ActAt=r.ActAt=now; l.Action=r.Action=SummonAction.Vise; l.To=r.To=cross;
                    nextSummonStrike[0]=now+ImprintSpec.AttackInterval;
                }
            }
            ImprintSummons[0]=l; ImprintSummons[1]=r;
        }

        float AbsorbImprintCover(float damage)
        {
            if(damage<=0) return 0;
            AstralPlayer guard=null; float nearest=float.PositiveInfinity;
            foreach(var p in RunDirector.Players)
            {
                if(!p || !p.HasImprint || p.Health.Value<=0 || p.ImprintNode.Value!=ImprintKind.Bastion ||
                    p.ImprintSummons.Count!=1 || p.ImprintSummons[0].Action==SummonAction.Hop) continue;
                var basePoint=p.ImprintSummons[0].Position;
                float distance=(basePoint-transform.position).sqrMagnitude;
                if(distance>=nearest || distance>p.ImprintSpec.CoverRadius*p.ImprintSpec.CoverRadius ||
                    Physics.Linecast(basePoint+Vector3.up,transform.position+Vector3.up,ImprintWorldMask,QueryTriggerInteraction.Ignore)) continue;
                nearest=distance; guard=p;
            }
            if(!guard) return damage;
            var spec=guard.ImprintSpec;
            int charges=guard.ImprintShell.Value+1; guard.ImprintShell.Value=(byte)(charges%3);
            var position=guard.ImprintSummons[0].Position;
            if(charges==3)
            {
                var attack=guard.BeginPlanetAttack(false,guard.transform.forward);
                foreach(var enemy in AstralEnemy.Snapshot)
                    if(Living(enemy) && enemy.SummonContact(position+Vector3.up*.8f,spec.ReturnRadius,out var contact))
                        enemy.TakeWeaponDamage(SummonFormula(ImprintKind.Bastion).Scaled(2).Evaluate(guard.Stats),guard,DamageMove.Summon,position,attack,contact);
                guard.SummonHitClientRpc(ImprintKind.Bastion,position,position,true,true);
            }
            else guard.EffectClientRpc(position+Vector3.up,new Color(1,.72f,.24f),.7f);
            return damage-Mathf.Min(spec.CoverPerHit,damage*.55f);
        }

        [ClientRpc] void WhipContactClientRpc(ulong enemyId,Vector3 body,Vector3 contact,Vector3 aim,bool first)
        {
            if(first && IsOwner) ImprintEffects.ClearBrands(NetworkObjectId);
            if(NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(enemyId,out var obj))
                ImprintEffects.Brand(this,obj.transform,body,ImprintSpec.OrderSeconds);
            ImprintEffects.Crack(this,contact,aim);
        }
        [ClientRpc] void SummonHitClientRpc(ImprintKind kind,Vector3 from,Vector3 to,bool burst,bool hit)
        {
            ImprintEffects.Attack(this,kind,from,to,burst,hit);
        }
    }
}
