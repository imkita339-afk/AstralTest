using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Presentation of carbine rounds. The server owns flight and damage (AstralPlayer.FirearmRounds.cs);
    // this flies the same ballistics locally from the muzzle and snaps to every server event.
    //   Comet   (I Карабин)          amber star with a sparkling comet tail; starburst on contact.
    //   Needle  (II Упор)            hypersonic white-violet needle; the path stays torn for a moment.
    //   Rift    (III Сингулярность)  hitscan: space bends into a dark thread, then zips shut (FirearmRiftVfx).
    //   Swarm   (II Манёвр)          turquoise darts corkscrewing toward prey.
    //   Tempest (III Шквал)          the same darts; the outer two of a burst fly arcs that meet the middle one at the aim point.
    //   Shrapnel(II Сближение)       molten slugs shedding sparks and slag; they ricochet once.
    //   Beam    (III Картечь)        hitscan: a fan of short red-hot laser lines (FirearmBeamVfx).
    internal sealed class FirearmRoundVfx : MonoBehaviour
    {
        static readonly Dictionary<long,FirearmRoundVfx> live=new Dictionary<long,FirearmRoundVfx>();
        static long Key(AstralPlayer owner,int id) => ((long)owner.NetworkObjectId<<32)|(uint)id;

        AstralPlayer owner;
        long key;
        FirearmRound family;
        RoundBallistics ballistics;
        Color tint;
        Vector3 position,velocity,muzzleOffset;
        float range,traveled,born,endedAt=-1,seed,nextEmit,holdUntil,arcTime;
        TempestArc arc;
        int floor;
        bool reduced;
        LineRenderer trail,sheath;
        EnemyVfxKit.Halo core,glow;
        readonly List<Vector3> history=new List<Vector3>(48);
        readonly List<Vector3> pathHistory=new List<Vector3>(48);
        readonly Vector3[] scratch=new Vector3[48];
        static readonly MaterialPropertyBlock lineBlock=new MaterialPropertyBlock();

        float TrailLength => family switch
        {
            FirearmRound.Needle => 40,
            FirearmRound.Swarm or FirearmRound.Tempest => 2.8f,
            FirearmRound.Shrapnel => 1.7f,
            _ => 3.4f
        };
        float FadeTime => family==FirearmRound.Needle ? .42f : .2f;

        // ------------------------------------------------------------------ public entry points
        internal static void Launch(AstralPlayer owner,int id,FirearmRound family,Vector3 origin,Vector3 muzzle,Vector3 velocity,float range,uint seed,Color tint,TempestArc arc=default)
        {
            if(!owner) return;
            var go=new GameObject("Firearm round / "+family){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var e=go.AddComponent<FirearmRoundVfx>();
            e.owner=owner;e.key=Key(owner,id);e.family=family;e.ballistics=FirearmRules.Ballistics(family);e.tint=tint;
            e.position=origin;e.velocity=velocity;e.range=range;e.born=Time.time;e.seed=(seed%1000)/1000f*Mathf.PI*2;
            e.muzzleOffset=muzzle-origin;e.reduced=PlanetVfxStyle.Reduced;e.arc=arc;
            e.floor=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            e.Build();
            e.history.Add(muzzle);e.pathHistory.Add(muzzle);
            if(live.TryGetValue(e.key,out var old) && old) Destroy(old.gameObject);
            live[e.key]=e;
        }

        internal static void Event(AstralPlayer owner,int id,AstralPlayer.GunRoundEvent kind,Vector3 point,Vector3 vector,bool counted)
        {
            if(!owner) return;
            live.TryGetValue(Key(owner,id),out var e);
            var family=e ? e.family : FirearmRound.Comet;
            Color tint=e ? e.tint : FirearmRules.RoundTint(family);
            Vector3 travel=e && e.velocity.sqrMagnitude>.01f ? e.velocity.normalized : vector.sqrMagnitude>.01f ? vector.normalized : Vector3.forward;
            switch(kind)
            {
                case AstralPlayer.GunRoundEvent.Body:
                    Impact(family,point,-travel,travel,tint,counted ? 1 : .6f);
                    if(e) e.End(point);
                    break;
                case AstralPlayer.GunRoundEvent.Pierce:
                    Impact(family,point,-travel,travel,tint,.75f,true);
                    if(e) e.position=point;
                    break;
                case AstralPlayer.GunRoundEvent.Ricochet:
                    Ricochet(point,vector,tint);
                    if(e) { e.position=point;e.velocity=vector;e.holdUntil=0;e.AddHistory(point,point); }
                    break;
                case AstralPlayer.GunRoundEvent.Wall:
                    Impact(family,point,vector,travel,tint,.85f,false,true);
                    if(e) e.End(point);
                    break;
                default:
                    Fizzle(point,travel,tint);
                    if(e) e.End(point);
                    break;
            }
        }

        internal static void MuzzleFlash(AstralPlayer owner,FirearmRound family,Vector3 muzzle,Vector3 direction,Color tint,bool merged)
        {
            if(!EnemyVfxKit.Near(muzzle,60)) return;
            direction=direction.sqrMagnitude>.001f ? direction.normalized : Vector3.forward;
            Color hot=Color.Lerp(tint,Color.white,.55f);
            switch(family)
            {
                case FirearmRound.Needle:
                    FirearmFlash.Play(muzzle,direction,tint,.7f,.12f,ring:.55f,ringWidth:.05f);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,8,muzzle,direction,.08f,new Vector2(18,30),new Vector2(.06f,.14f),new Vector2(.03f,.06f),hot,tint);
                    break;
                case FirearmRound.Rift:
                    FirearmFlash.Play(muzzle,direction,tint,merged ? 1.9f : 1.1f,merged ? .3f : .18f,ring:merged ? 1.4f : .8f,ringWidth:.08f,implode:true);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,merged ? 26 : 12,muzzle,-direction,1,new Vector2(.4f,1.4f),new Vector2(.25f,.5f),new Vector2(.05f,.12f),tint,hot,.5f);
                    break;
                case FirearmRound.Swarm:
                case FirearmRound.Tempest:
                    FirearmFlash.Play(muzzle,direction,tint,.55f,.1f,ring:.35f,ringWidth:.04f);
                    for(int i=0;i<5;i++)
                    {
                        float a=i/5f*Mathf.PI*2+Time.time*9;
                        Vector3 side=Vector3.Cross(direction,Vector3.up).normalized,up=Vector3.Cross(side,direction);
                        Vector3 swirl=(side*Mathf.Cos(a)+up*Mathf.Sin(a))*2.2f+direction*5;
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,muzzle,swirl,.3f,.07f,Color.Lerp(tint,Color.white,.3f));
                    }
                    break;
                case FirearmRound.Beam:
                    FirearmFlash.Play(muzzle,direction,tint,1.05f,.09f,ring:.6f,ringWidth:.05f);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,12,muzzle,direction,.4f,new Vector2(10,22),new Vector2(.06f,.16f),new Vector2(.025f,.05f),new Color(1,.92f,.85f),tint);
                    break;
                case FirearmRound.Shrapnel:
                    FirearmFlash.Play(muzzle,direction,new Color(1,.62f,.3f,tint.a),1.15f,.11f,ring:.0f);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,18,muzzle,direction,.45f,new Vector2(6,16),new Vector2(.12f,.3f),new Vector2(.03f,.07f),new Color(1,.85f,.5f),new Color(1,.4f,.15f));
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,5,muzzle+direction*.25f,direction,.5f,new Vector2(.6f,1.6f),new Vector2(.5f,.9f),new Vector2(.25f,.45f),
                        new Color(.32f,.27f,.26f,.45f),new Color(.2f,.17f,.18f,.3f));
                    break;
                default:
                    FirearmFlash.Play(muzzle,direction,tint,.8f,.1f,ring:.4f,ringWidth:.045f,star:true);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,7,muzzle,direction,.25f,new Vector2(8,15),new Vector2(.08f,.18f),new Vector2(.03f,.05f),hot,tint);
                    break;
            }
        }

        internal static void Beam(Vector3 muzzle,Vector3 end,Vector3 wallNormal,Color tint,bool body,bool counted)
            => FirearmBeamVfx.Play(muzzle,end,wallNormal,tint,body,counted);
        internal static void Rift(AstralPlayer owner,Vector3 muzzle,Vector3 end,Vector3 wallNormal,Color tint,bool merged)
            => FirearmRiftVfx.Play(owner,muzzle,end,wallNormal,tint,merged);
        internal static void RiftImpact(Vector3 point,Vector3 travel,Color tint,bool merged,bool first)
        {
            if(!EnemyVfxKit.Near(point,70)) return;
            Color hot=Color.Lerp(tint,Color.white,.6f);
            FirearmFlash.Play(point,travel,tint,merged ? 2.4f : 1.3f,merged ? .42f : .24f,ring:merged ? 2.2f : 1.1f,ringWidth:.09f,implode:true);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,merged ? 26 : 14,point,travel,.35f,new Vector2(8,22),new Vector2(.12f,.28f),new Vector2(.03f,.07f),hot,tint);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,merged ? 18 : 8,point,Vector3.zero,1,new Vector2(.5f,2.2f),new Vector2(.3f,.6f),new Vector2(.06f,.14f),tint,hot,.2f);
        }

        // ------------------------------------------------------------------ impacts
        static void Impact(FirearmRound family,Vector3 point,Vector3 normal,Vector3 travel,Color tint,float scale,bool through=false,bool wall=false)
        {
            if(!EnemyVfxKit.Near(point,70)) return;
            normal=normal.sqrMagnitude>.001f ? normal.normalized : -travel;
            Color hot=Color.Lerp(tint,Color.white,.6f);
            switch(family)
            {
                case FirearmRound.Needle:
                    // Through-and-through: the burst leaves the far side along the flight.
                    FirearmFlash.Play(point,travel,tint,1.1f*scale,.16f,ring:.8f*scale,ringWidth:.05f);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,(int)(16*scale),point,through ? travel : normal,.3f,new Vector2(10,26),new Vector2(.08f,.2f),new Vector2(.025f,.05f),hot,tint);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,(int)(8*scale),point,Vector3.zero,1,new Vector2(.3f,1.2f),new Vector2(.3f,.55f),new Vector2(.05f,.1f),tint,hot);
                    break;
                case FirearmRound.Swarm:
                case FirearmRound.Tempest:
                    FirearmFlash.Play(point,normal,tint,.85f*scale,.12f,ring:.55f*scale,ringWidth:.04f);
                    for(int i=0;i<(int)(10*scale*EnemyVfxKit.Budget);i++)
                    {
                        float a=i*2.39996f;
                        Vector3 side=Vector3.Cross(normal,Vector3.up);if(side.sqrMagnitude<.01f) side=Vector3.right;side.Normalize();
                        Vector3 up=Vector3.Cross(side,normal);
                        Vector3 way=(side*Mathf.Cos(a)+up*Mathf.Sin(a))*Random.Range(2.5f,4.5f)+normal*Random.Range(.5f,2);
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,point,way,Random.Range(.25f,.45f),Random.Range(.05f,.09f),Color.Lerp(tint,Color.white,Random.value*.5f));
                    }
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,(int)(6*scale),point,normal,.6f,new Vector2(5,11),new Vector2(.08f,.16f),new Vector2(.02f,.04f),hot,tint);
                    break;
                case FirearmRound.Shrapnel:
                    FirearmFlash.Play(point,normal,new Color(1,.55f,.25f,tint.a),.95f*scale,.12f,ring:0);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,(int)(14*scale),point,Vector3.Reflect(travel,normal)+normal*.4f,.55f,new Vector2(5,14),new Vector2(.15f,.4f),new Vector2(.025f,.06f),
                        new Color(1,.9f,.55f),new Color(1,.38f,.12f));
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Debris,(int)(4*scale),point,normal,.7f,new Vector2(2,5),new Vector2(.35f,.7f),new Vector2(.04f,.08f),new Color(.3f,.12f,.06f),new Color(.9f,.35f,.1f));
                    if(wall) EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,3,point,normal,.6f,new Vector2(.4f,1.1f),new Vector2(.5f,.9f),new Vector2(.2f,.4f),
                        new Color(.3f,.26f,.25f,.4f),new Color(.2f,.18f,.18f,.25f));
                    if(wall && normal.y>.6f) EnemyVfxKit.GroundGlow(point,.35f,new Color(1,.42f,.14f),.9f);
                    break;
                default:
                    FirearmFlash.Play(point,normal,tint,1.05f*scale,.14f,ring:.7f*scale,ringWidth:.05f,star:true);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,(int)(12*scale),point,normal,.75f,new Vector2(5,13),new Vector2(.12f,.26f),new Vector2(.025f,.05f),hot,tint);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,(int)(9*scale),point,normal,1,new Vector2(.4f,1.6f),new Vector2(.35f,.7f),new Vector2(.05f,.1f),tint,new Color(1,.95f,.75f),.1f);
                    if(wall && normal.y>.6f) EnemyVfxKit.GroundGlow(point,.4f,tint,.7f);
                    break;
            }
        }
        static void Ricochet(Vector3 point,Vector3 velocity,Color tint)
        {
            if(!EnemyVfxKit.Near(point,60)) return;
            Vector3 way=velocity.sqrMagnitude>.01f ? velocity.normalized : Vector3.up;
            FirearmFlash.Play(point,way,new Color(1,.75f,.45f,tint.a),.7f,.1f,ring:.35f,ringWidth:.035f);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,12,point,way,.35f,new Vector2(8,18),new Vector2(.1f,.25f),new Vector2(.02f,.045f),new Color(1,.95f,.7f),new Color(1,.5f,.2f));
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Debris,2,point,way,.8f,new Vector2(2,4),new Vector2(.3f,.5f),new Vector2(.03f,.06f),new Color(.3f,.12f,.06f),new Color(.8f,.3f,.08f));
        }
        static void Fizzle(Vector3 point,Vector3 travel,Color tint)
        {
            if(!EnemyVfxKit.Near(point,50)) return;
            FirearmFlash.Play(point,travel,tint,.4f,.12f,ring:0);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,5,point,travel,.9f,new Vector2(.3f,1.1f),new Vector2(.3f,.6f),new Vector2(.04f,.08f),tint,Color.Lerp(tint,Color.white,.4f),.1f);
        }

        // ------------------------------------------------------------------ flight
        void Build()
        {
            trail=EnemyVfxKit.Ribbon("Round trail",transform,48);
            float width=family switch { FirearmRound.Needle => .055f, FirearmRound.Swarm or FirearmRound.Tempest => .1f, FirearmRound.Shrapnel => .15f, _ => .17f };
            trail.widthMultiplier=width;
            trail.widthCurve=family==FirearmRound.Needle ? new AnimationCurve(new Keyframe(0,1),new Keyframe(.15f,.7f),new Keyframe(1,.35f))
                : new AnimationCurve(new Keyframe(0,1),new Keyframe(.3f,.6f),new Keyframe(1,0));
            Color hot=Color.Lerp(tint,Color.white,.65f);
            trail.colorGradient=family switch
            {
                FirearmRound.Shrapnel => EnemyVfxKit.Gradient((0,new Color(1,.95f,.75f,1)),(.25f,new Color(1,.55f,.2f,.9f)),(.7f,new Color(.75f,.18f,.06f,.45f)),(1,new Color(.3f,.08f,.05f,0))),
                FirearmRound.Needle => EnemyVfxKit.Gradient((0,new Color(1,1,1,1)),(.1f,new Color(hot.r,hot.g,hot.b,.95f)),(1,new Color(tint.r,tint.g,tint.b,.35f))),
                _ => EnemyVfxKit.Gradient((0,new Color(1,1,1,1)),(.15f,new Color(hot.r,hot.g,hot.b,.95f)),(.6f,new Color(tint.r,tint.g,tint.b,.6f)),(1,new Color(tint.r,tint.g,tint.b,0)))
            };
            if(family==FirearmRound.Needle || FirearmRules.SwarmLike(family) || family==FirearmRound.Comet)
            {
                sheath=EnemyVfxKit.Ribbon("Round sheath",transform,48);
                sheath.widthMultiplier=family==FirearmRound.Needle ? .32f : FirearmRules.SwarmLike(family) ? .05f : .5f;
                sheath.widthCurve=family==FirearmRound.Needle ? new AnimationCurve(new Keyframe(0,.4f),new Keyframe(.08f,1),new Keyframe(1,.6f))
                    : new AnimationCurve(new Keyframe(0,1),new Keyframe(1,0));
                sheath.colorGradient=EnemyVfxKit.Gradient((0,new Color(tint.r,tint.g,tint.b,FirearmRules.SwarmLike(family) ? .7f : .4f)),(1,new Color(tint.r,tint.g,tint.b,0)));
            }
            core=new EnemyVfxKit.Halo("Round core",transform);
            glow=new EnemyVfxKit.Halo("Round glow",transform);
        }

        void AddHistory(Vector3 head,Vector3 path)
        {
            history.Insert(0,head);pathHistory.Insert(0,path);
            if(history.Count>46) { history.RemoveAt(history.Count-1);pathHistory.RemoveAt(pathHistory.Count-1); }
        }

        void End(Vector3 point)
        {
            if(endedAt>=0) return;
            position=point;endedAt=Time.time;
            AddHistory(point,point);
            core.Hide();
            if(live.TryGetValue(key,out var e) && e==this) live.Remove(key);
        }

        void Update()
        {
            float now=Time.time,dt=Mathf.Min(Time.deltaTime,.05f);
            if(!owner || now-born>3.5f || RunDirector.Instance && floor!=RunDirector.Instance.Floor.Value.Revision) { Destroy(gameObject);return; }
            float age=now-born;
            if(endedAt<0) Fly(dt,age);
            Draw(now,age);
            if(endedAt>=0 && now-endedAt>FadeTime) Destroy(gameObject);
        }

        void Fly(float dt,float age)
        {
            Vector3 step;
            if(arc.Valid && arcTime<arc.Duration && holdUntil<=0)
            {
                // Шквал: follow the same arc as the server, then fly straight on.
                arcTime=Mathf.Min(arc.Duration,arcTime+dt);
                float t=arcTime/arc.Duration;
                step=arc.At(t)-position;velocity=arc.Heading(t)*ballistics.Speed;
            }
            else
            {
                if(ballistics.Seek>0) Steer(dt);
                velocity+=Vector3.down*ballistics.Gravity*dt;
                step=velocity*dt;
            }
            float length=step.magnitude;
            if(traveled+length>range+.5f) { step*=Mathf.Max(0,range+.5f-traveled)/Mathf.Max(.0001f,length);length=step.magnitude; }
            // Hold at walls until the server says ricochet or stop; never draw through geometry.
            if(holdUntil<=0 && length>.0001f && Physics.Raycast(position,step/length,out var hit,length,~(1<<2),QueryTriggerInteraction.Ignore) &&
               !hit.collider.GetComponentInParent<AstralPlayer>() && !hit.collider.GetComponentInParent<AstralEnemy>())
            { step=step/length*hit.distance;length=hit.distance;holdUntil=Time.time; }
            if(holdUntil>0) { step=Vector3.zero;length=0; }
            position+=step;traveled+=length;

            // Visual head: starts at the muzzle and settles onto the server line within ~0.1 s.
            float settle=Mathf.Clamp01(age/.1f);
            Vector3 head=position+muzzleOffset*(1-settle*settle*(3-2*settle));
            Vector3 path=head;
            if(FirearmRules.SwarmLike(family) && !reduced)
            {
                Vector3 forward=velocity.sqrMagnitude>.01f ? velocity.normalized : Vector3.forward;
                Vector3 side=Vector3.Cross(forward,Vector3.up);if(side.sqrMagnitude<.01f) side=Vector3.right;side.Normalize();
                Vector3 up=Vector3.Cross(side,forward);
                float spin=age*38+seed,amp=Mathf.Lerp(family==FirearmRound.Tempest ? .14f : .32f,.07f,Mathf.Clamp01(age/.28f));
                head+=(side*Mathf.Cos(spin)+up*Mathf.Sin(spin))*amp;
            }
            AddHistory(head,path);
            Emit(head,dt);
        }

        void Steer(float dt)
        {
            Vector3 heading=velocity.normalized;
            float cone=Mathf.Cos(ballistics.SeekCone*Mathf.Deg2Rad),best=float.PositiveInfinity;Vector3 bestWay=heading;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                Vector3 offset=enemy.ClosestDamageCenter(position)-position;
                float distance=offset.magnitude;
                if(distance<.3f || distance>ballistics.SeekRange) continue;
                Vector3 way=offset/distance;float facing=Vector3.Dot(way,heading);
                if(facing<cone) continue;
                float score=distance*(2-facing);
                if(score<best) { best=score;bestWay=way; }
            }
            if(best<float.PositiveInfinity) velocity=Vector3.RotateTowards(heading,bestWay,ballistics.Seek*Mathf.Deg2Rad*dt,0)*velocity.magnitude;
        }

        void Emit(Vector3 head,float dt)
        {
            if(Time.time<nextEmit || !EnemyVfxKit.Near(head,45)) return;
            Vector3 back=velocity.sqrMagnitude>.01f ? -velocity.normalized : Vector3.back;
            switch(family)
            {
                case FirearmRound.Comet:
                    nextEmit=Time.time+(reduced ? .05f : .014f);
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,head+Random.insideUnitSphere*.08f,back*Random.Range(1,3)+Random.insideUnitSphere*.8f,Random.Range(.25f,.5f),Random.Range(.04f,.09f),
                        Color.Lerp(tint,new Color(1,.96f,.8f),Random.value));
                    if(Random.value<.3f) EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,head,back*Random.Range(3,6)+Random.insideUnitSphere*2,.12f,.03f,new Color(1,.9f,.6f));
                    break;
                case FirearmRound.Needle:
                    nextEmit=Time.time+(reduced ? .04f : .012f);
                    // Motes drift back into the tear behind the needle.
                    for(int i=0;i<2;i++)
                    {
                        Vector3 off=Random.onUnitSphere*.45f;
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,head+back*Random.Range(0,2.5f)+off,-off*2.2f,Random.Range(.25f,.45f),Random.Range(.03f,.07f),Color.Lerp(tint,Color.white,.4f));
                    }
                    break;
                case FirearmRound.Swarm:
                case FirearmRound.Tempest:
                    nextEmit=Time.time+(reduced ? .05f : .018f);
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,head,back*1.5f+Random.insideUnitSphere*.6f,Random.Range(.18f,.32f),Random.Range(.03f,.06f),Color.Lerp(tint,Color.white,Random.value*.5f));
                    break;
                case FirearmRound.Shrapnel:
                    nextEmit=Time.time+(reduced ? .05f : .02f);
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,head,back*Random.Range(2,5)+Random.insideUnitSphere*2.5f+Vector3.up,Random.Range(.12f,.3f),Random.Range(.02f,.04f),
                        Color.Lerp(new Color(1,.85f,.5f),new Color(1,.35f,.1f),Random.value));
                    if(!reduced && Random.value<.25f)
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,head+back*.3f,Vector3.up*.4f+Random.insideUnitSphere*.3f,Random.Range(.4f,.7f),Random.Range(.12f,.22f),new Color(.28f,.24f,.24f,.35f));
                    if(!reduced && Random.value<.12f)
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,head,back*2+Random.insideUnitSphere*1.5f,.5f,.04f,new Color(.55f,.18f,.06f));
                    break;
            }
        }

        void Draw(float now,float age)
        {
            float fade=endedAt<0 ? 1 : 1-Mathf.Clamp01((now-endedAt)/FadeTime);
            float alpha=tint.a*fade;
            Vector3 head=history.Count>0 ? history[0] : position;
            Vector3 forward=velocity.sqrMagnitude>.01f ? velocity.normalized : Vector3.forward;

            // Trail: walk back along the drawn history up to the family's length.
            float length=TrailLength;
            if(endedAt>=0 && family!=FirearmRound.Needle) length*=fade;
            int n=BuildTrail(history,length);
            Upload(trail,n,alpha*(family==FirearmRound.Needle && endedAt>=0 ? Mathf.Lerp(.4f,1,Mathf.Sin(now*60)*.5f+.5f) : 1));
            if(sheath)
            {
                int m=BuildTrail(FirearmRules.SwarmLike(family) ? pathHistory : history,family==FirearmRound.Needle ? length : length*.6f);
                if(family==FirearmRound.Needle && endedAt>=0) sheath.widthMultiplier=.32f*(1+(1-fade)*1.6f);
                Upload(sheath,m,alpha*(family==FirearmRound.Needle ? .55f : .8f));
            }

            if(endedAt>=0) { glow.Show(head,.6f*fade,tint,fade*.6f);return; }
            float flicker=reduced ? 1 : .85f+.15f*Mathf.Sin(now*55+seed*7);
            Color hot=Color.Lerp(tint,Color.white,.7f);hot.a=alpha;
            Color halo=tint;halo.a=alpha;
            switch(family)
            {
                case FirearmRound.Needle: core.Show(head,.32f,hot,1.6f);glow.Show(head,.9f*flicker,halo,.7f);break;
                case FirearmRound.Swarm:
                case FirearmRound.Tempest: core.Show(head,.26f*flicker,hot,1.3f);glow.Show(head,.7f,halo,.55f);break;
                case FirearmRound.Shrapnel:
                    core.Show(head,.3f*flicker,new Color(1,.92f,.7f,alpha),1.5f);glow.Show(head,.85f*flicker,new Color(1,.45f,.15f,alpha),.7f);break;
                default:
                    // The comet's star pulses as it twinkles.
                    float twinkle=reduced ? 1 : .8f+.35f*Mathf.Abs(Mathf.Sin(now*23+seed));
                    core.Show(head,.38f*twinkle,hot,1.6f);glow.Show(head,1.25f*flicker,halo,.6f);break;
            }
        }

        int BuildTrail(List<Vector3> points,float length)
        {
            if(points.Count==0) return 0;
            int n=0;scratch[n++]=points[0];
            float walked=0;
            for(int i=1;i<points.Count && n<scratch.Length;i++)
            {
                float segment=Vector3.Distance(points[i-1],points[i]);
                if(segment<.0001f) continue;
                if(walked+segment>=length) { scratch[n++]=Vector3.Lerp(points[i-1],points[i],(length-walked)/segment);return n; }
                walked+=segment;scratch[n++]=points[i];
            }
            return n;
        }
        void Upload(LineRenderer line,int n,float alpha)
        {
            if(n<2 || alpha<=.003f) { line.enabled=false;return; }
            line.enabled=true;line.positionCount=n;
            for(int i=0;i<n;i++) line.SetPosition(i,scratch[i]);
            line.GetPropertyBlock(lineBlock);lineBlock.SetColor("_Tint",new Color(1,1,1,Mathf.Clamp01(alpha)));lineBlock.SetFloat("_Intensity",1);line.SetPropertyBlock(lineBlock);
        }

        void OnDestroy()
        {
            core?.Destroy();glow?.Destroy();
            if(live.TryGetValue(key,out var e) && e==this) live.Remove(key);
        }
    }

    // A one-shot light: flash, optional expanding (or imploding) ring and a four-point star glint.
    internal sealed class FirearmFlash : MonoBehaviour
    {
        EnemyVfxKit.Halo flash,star;
        LineRenderer ring,cross;
        Vector3 axis;
        Color tint;
        float size,life,born,ringRadius,ringWidth;
        bool implode,glint;
        static readonly MaterialPropertyBlock block=new MaterialPropertyBlock();

        internal static void Play(Vector3 point,Vector3 axis,Color tint,float size,float life,float ring=0,float ringWidth=.05f,bool implode=false,bool star=false)
        {
            if(PlanetVfxStyle.Reduced) { ring*=.6f;life*=.8f;star=false; }
            var go=new GameObject("Firearm flash"){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            go.transform.position=point;
            var f=go.AddComponent<FirearmFlash>();
            f.axis=axis.sqrMagnitude>.001f ? axis.normalized : Vector3.up;f.tint=tint;f.size=size;f.life=Mathf.Max(.04f,life);f.born=Time.time;
            f.ringRadius=ring;f.ringWidth=ringWidth;f.implode=implode;f.glint=star;
            f.flash=new EnemyVfxKit.Halo("Flash",go.transform);
            if(star) f.star=new EnemyVfxKit.Halo("Glint core",go.transform);
            if(ring>0)
            {
                f.ring=EnemyVfxKit.Ribbon("Shock ring",go.transform,33);f.ring.loop=true;f.ring.positionCount=32;
                f.ring.widthMultiplier=ringWidth;f.ring.widthCurve=AnimationCurve.Constant(0,1,1);
            }
            if(star)
            {
                f.cross=EnemyVfxKit.Ribbon("Glint",go.transform,5);f.cross.positionCount=5;
                f.cross.widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.25f,.6f),new Keyframe(.5f,1.6f),new Keyframe(.75f,.6f),new Keyframe(1,0));
            }
            f.Tick();
        }
        void Update() => Tick();
        void Tick()
        {
            float t=(Time.time-born)/life;
            if(t>=1) { Destroy(gameObject);return; }
            Vector3 p=transform.position;
            float fade=(1-t)*(1-t);
            Color c=tint;
            flash.Show(p,size*(implode ? Mathf.Lerp(1.3f,.2f,t) : Mathf.Lerp(.6f,1.25f,VfxMotion.EaseOut(t))),c,1.6f*fade);
            if(star!=null) star.Show(p,size*.35f,Color.Lerp(c,Color.white,.7f),2*fade);
            if(ring)
            {
                float r=implode ? Mathf.Lerp(ringRadius,ringRadius*.1f,VfxMotion.EaseOut(t)) : Mathf.Lerp(ringRadius*.2f,ringRadius,VfxMotion.EaseOut(t));
                Vector3 side=Vector3.Cross(axis,Vector3.up);if(side.sqrMagnitude<.01f) side=Vector3.right;side.Normalize();
                Vector3 up=Vector3.Cross(side,axis);
                for(int i=0;i<32;i++) { float a=i/32f*Mathf.PI*2;ring.SetPosition(i,p+(side*Mathf.Cos(a)+up*Mathf.Sin(a))*r); }
                ring.enabled=true;Tint(ring,Color.Lerp(c,Color.white,.35f),fade);
            }
            if(cross)
            {
                // A lens-flare cross that rotates a little as it fades.
                var view=Camera.main;
                Vector3 right=view ? view.transform.right : Vector3.right,up=view ? view.transform.up : Vector3.up;
                float spin=t*.6f,len=size*1.4f*(1-t*.5f);
                Vector3 a=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*len;
                cross.positionCount=5;
                cross.SetPosition(0,p-a);cross.SetPosition(1,p-a*.5f);cross.SetPosition(2,p);cross.SetPosition(3,p+a*.5f);cross.SetPosition(4,p+a);
                cross.widthMultiplier=size*.14f;cross.enabled=true;Tint(cross,Color.Lerp(c,Color.white,.6f),fade);
            }
        }
        static void Tint(LineRenderer line,Color c,float alpha)
        {
            line.startColor=line.endColor=c;
            line.GetPropertyBlock(block);block.SetColor("_Tint",new Color(1,1,1,Mathf.Clamp01(alpha*c.a)));block.SetFloat("_Intensity",1.2f);line.SetPropertyBlock(block);
        }
        void OnDestroy() { flash?.Destroy();star?.Destroy(); }
    }

    // III Картечь: one short laser per pellet. It lights up muzzle-to-end at once, then the tail retreats into the
    // end point while the line thins out. A white-hot core inside a red beam inside a faint haze.
    internal sealed class FirearmBeamVfx : MonoBehaviour
    {
        LineRenderer haze,beam,core;
        Vector3 from,to;
        Color tint;
        float born,life;
        static readonly MaterialPropertyBlock block=new MaterialPropertyBlock();

        internal static void Play(Vector3 from,Vector3 to,Vector3 wallNormal,Color tint,bool body,bool counted)
        {
            if(!EnemyVfxKit.Near(from,70) && !EnemyVfxKit.Near(to,70)) return;
            var go=new GameObject("Buckshot beam"){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var e=go.AddComponent<FirearmBeamVfx>();
            e.from=from;e.to=to;e.tint=tint;e.born=Time.time;e.life=PlanetVfxStyle.Reduced ? .1f : .17f;
            e.haze=Line("Beam haze",go.transform);e.beam=Line("Beam",go.transform);e.core=Line("Beam core",go.transform);
            e.Tick();

            Vector3 dir=to-from;float length=dir.magnitude;dir=length>.001f ? dir/length : Vector3.forward;
            Color hot=Color.Lerp(tint,Color.white,.7f);
            if(body)
            {
                FirearmFlash.Play(to,-dir,tint,counted ? .8f : .5f,.1f,ring:counted ? .45f : 0,ringWidth:.035f);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,counted ? 8 : 4,to,-dir,.6f,new Vector2(5,13),new Vector2(.08f,.2f),new Vector2(.02f,.045f),hot,tint);
            }
            else if(wallNormal.sqrMagnitude>.01f)
            {
                FirearmFlash.Play(to,wallNormal,tint,.45f,.12f);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,5,to,Vector3.Reflect(dir,wallNormal)+wallNormal*.4f,.5f,new Vector2(4,10),new Vector2(.1f,.25f),new Vector2(.02f,.04f),hot,tint);
                if(wallNormal.y>.6f) EnemyVfxKit.GroundGlow(to,.22f,tint,.5f);
            }
            else EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,3,to,dir,.8f,new Vector2(.3f,1),new Vector2(.2f,.4f),new Vector2(.03f,.06f),tint,hot,.1f);
            // A few embers hang along the line for a moment.
            int motes=Mathf.RoundToInt(Mathf.Min(6,length*.5f)*EnemyVfxKit.Budget);
            for(int i=0;i<motes;i++)
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,Vector3.Lerp(from,to,Random.value)+Random.insideUnitSphere*.05f,Random.insideUnitSphere*.4f+dir*.6f,
                    Random.Range(.15f,.3f),Random.Range(.025f,.05f),Color.Lerp(tint,Color.white,Random.value*.6f));
        }
        static LineRenderer Line(string name,Transform parent)
        {
            var line=EnemyVfxKit.Ribbon(name,parent,2);
            line.positionCount=2;line.widthCurve=new AnimationCurve(new Keyframe(0,.55f),new Keyframe(.2f,1),new Keyframe(1,.8f));
            return line;
        }
        void Update() => Tick();
        void Tick()
        {
            float t=(Time.time-born)/life;
            if(t>=1) { Destroy(gameObject);return; }
            Vector3 tail=Vector3.Lerp(from,to,t*t*.75f);
            float fade=1-t,thin=1-t*.6f;
            Set(haze,tail,.3f*thin,tint,.28f*fade);
            Set(beam,tail,.1f*thin,tint,.95f*fade);
            Set(core,tail,.032f*thin,Color.Lerp(tint,Color.white,.85f),fade);
        }
        void Set(LineRenderer line,Vector3 tail,float width,Color color,float alpha)
        {
            line.SetPosition(0,tail);line.SetPosition(1,to);
            line.widthMultiplier=width;line.startColor=line.endColor=color;line.enabled=alpha>.003f;
            line.GetPropertyBlock(block);block.SetColor("_Tint",new Color(1,1,1,Mathf.Clamp01(alpha*color.a)));block.SetFloat("_Intensity",1.3f);line.SetPropertyBlock(block);
        }
    }

    // III Сингулярность: no flight. Space tears along the line, bends toward a dark thread, spirals in and zips shut
    // from the muzzle to the end. The merged shot is wider, longer and collapses into an implosion.
    internal sealed class FirearmRiftVfx : MonoBehaviour
    {
        static Material lens;
        LineRenderer tear,sheath,thread;
        LineRenderer[] spiral;
        Vector3 from,to,wallNormal;
        Color tint;
        float born,life,width;
        bool merged,imploded;
        readonly Vector3[] points=new Vector3[40],twisted=new Vector3[40];
        static readonly MaterialPropertyBlock block=new MaterialPropertyBlock();

        static Material Lens
        {
            get
            {
                if(lens) return lens;
                var shader=Resources.Load<Shader>("FirearmVfx/RiftLens");
                if(!shader || !shader.isSupported) return null;
                return lens=new Material(shader){name="Firearm VFX / Rift lens",hideFlags=HideFlags.HideAndDontSave};
            }
        }

        internal static void Play(AstralPlayer owner,Vector3 from,Vector3 to,Vector3 wallNormal,Color tint,bool merged)
        {
            var go=new GameObject("Singularity rift"){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var e=go.AddComponent<FirearmRiftVfx>();
            e.from=from;e.to=to;e.wallNormal=wallNormal;e.tint=tint;e.merged=merged;e.born=Time.time;
            e.life=PlanetVfxStyle.Reduced ? .35f : merged ? .95f : .6f;e.width=merged ? 1.25f : .62f;
            e.Build();e.Tick();
            float length=Vector3.Distance(from,to);
            Vector3 dir=(to-from)/Mathf.Max(.01f,length);
            // Matter around the line is drawn into the tear.
            int motes=Mathf.RoundToInt(Mathf.Min(60,length*(merged ? 2.4f : 1.4f))*EnemyVfxKit.Budget);
            Vector3 side=Vector3.Cross(dir,Vector3.up);if(side.sqrMagnitude<.01f) side=Vector3.right;side.Normalize();
            Vector3 up=Vector3.Cross(side,dir);
            for(int i=0;i<motes;i++)
            {
                float s=Random.value,a=Random.value*Mathf.PI*2,r=Random.Range(.35f,merged ? 1.5f : .9f);
                Vector3 radial=side*Mathf.Cos(a)+up*Mathf.Sin(a);
                Vector3 p=Vector3.Lerp(from,to,s)+radial*r;
                if(!EnemyVfxKit.Near(p,60)) continue;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,p,-radial*r*Random.Range(2.2f,3.4f)+dir*Random.Range(-.5f,1.5f),Random.Range(.28f,.45f),Random.Range(.04f,.1f),
                    Color.Lerp(tint,Color.white,Random.value*.5f));
            }
            if(wallNormal.sqrMagnitude>.01f)
            {
                FirearmFlash.Play(to,wallNormal,tint,merged ? 1.6f : 1,.22f,ring:merged ? 1.3f : .7f,ringWidth:.06f,implode:true);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,merged ? 16 : 8,to,wallNormal,.5f,new Vector2(5,14),new Vector2(.12f,.25f),new Vector2(.025f,.05f),Color.Lerp(tint,Color.white,.5f),tint);
            }
        }

        void Build()
        {
            var material=Lens;
            if(material)
            {
                tear=EnemyVfxKit.Ribbon("Rift lens",transform,points.Length);tear.sharedMaterial=material;
            }
            sheath=EnemyVfxKit.Ribbon("Rift horizon",transform,points.Length);
            thread=EnemyVfxKit.Ribbon("Rift thread",transform,points.Length);
            spiral=new LineRenderer[PlanetVfxStyle.Reduced ? 0 : 2];
            for(int i=0;i<spiral.Length;i++) spiral[i]=EnemyVfxKit.Ribbon("Rift spiral "+i,transform,points.Length);
        }

        void Update() => Tick();
        void Tick()
        {
            float age=Time.time-born,t=age/life;
            if(t>=1)
            {
                if(merged && !imploded) Implode();
                Destroy(gameObject);return;
            }
            // 0–12%: the tear runs out from the muzzle. Then it holds, and from 45% zips shut toward the end.
            float open=Mathf.Clamp01(t/.12f);
            float close=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,t));
            Vector3 dir=to-from;float length=dir.magnitude;dir=length>.001f ? dir/length : Vector3.forward;
            Vector3 head=Vector3.Lerp(from,to,VfxMotion.EaseOut(open)),tail=Vector3.Lerp(from,to,close);
            float swell=Mathf.Sin(Mathf.Clamp01(t*1.6f)*Mathf.PI*.5f)*(1-close*.85f);
            var view=Camera.main;
            Vector3 side=view ? Vector3.Cross(dir,view.transform.position-from).normalized : Vector3.Cross(dir,Vector3.up).normalized;
            if(side.sqrMagnitude<.01f) side=Vector3.right;
            Vector3 up=Vector3.Cross(side,dir);
            int n=points.Length;
            for(int i=0;i<n;i++) points[i]=Vector3.Lerp(tail,head,i/(n-1f));

            if(tear) { Set(tear,n,points,width*swell,new Color(.04f,0,.08f,tint.a*swell),1,null); }
            Set(sheath,n,points,width*.55f*swell,tint,.55f*swell,Envelope);
            Set(thread,n,points,.07f*(merged ? 1.8f : 1)*(.4f+swell),Color.Lerp(tint,Color.white,.75f),1.2f*(1-close*.5f),Envelope);
            for(int k=0;k<spiral.Length;k++)
            {
                // Two filaments wind into the thread, tightening as the tear closes.
                var p=twisted;
                float radius=width*.45f*(1-close)*(1-t*.4f),twist=age*(merged ? 26 : 34)+k*Mathf.PI;
                for(int i=0;i<n;i++)
                {
                    float s=i/(n-1f),a=twist+s*length*2.1f;
                    p[i]=points[i]+(side*Mathf.Cos(a)+up*Mathf.Sin(a))*radius*Mathf.Sin(s*Mathf.PI*.9f+.3f);
                }
                Set(spiral[k],n,p,.045f*(merged ? 1.6f : 1),Color.Lerp(tint,Color.white,.3f),.9f*swell,null);
            }
            if(merged && !imploded && t>.82f) Implode();
        }
        static float Envelope(float s) => Mathf.Clamp01(Mathf.Min(s*6,(1-s)*10));

        void Implode()
        {
            imploded=true;
            if(!EnemyVfxKit.Near(to,70)) return;
            FirearmFlash.Play(to,(to-from).normalized,tint,3.2f,.5f,ring:2.6f,ringWidth:.12f,implode:true);
            int count=Mathf.RoundToInt(36*EnemyVfxKit.Budget);
            for(int i=0;i<count;i++)
            {
                Vector3 radial=Random.onUnitSphere;float r=Random.Range(1.4f,2.6f);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,to+radial*r,-radial*r/.35f,.35f,Random.Range(.06f,.14f),Color.Lerp(tint,Color.white,Random.value*.6f));
            }
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,22,to,Vector3.zero,1,new Vector2(10,24),new Vector2(.15f,.35f),new Vector2(.03f,.07f),Color.white,tint);
        }

        void Set(LineRenderer line,int n,Vector3[] p,float lineWidth,Color color,float alpha,System.Func<float,float> envelope)
        {
            if(!line) return;
            if(lineWidth<=.002f || alpha<=.003f) { line.enabled=false;return; }
            line.enabled=true;line.positionCount=n;line.SetPositions(p);
            line.widthMultiplier=lineWidth;
            if(envelope!=null)
            {
                var keys=new Keyframe[5];
                for(int i=0;i<5;i++) keys[i]=new Keyframe(i/4f,Mathf.Max(.05f,envelope(i/4f)));
                line.widthCurve=new AnimationCurve(keys);
            }
            line.startColor=line.endColor=color;
            line.GetPropertyBlock(block);
            if(line.sharedMaterial==lens) { block.SetFloat("_Strength",(merged ? .06f : .035f)*Mathf.Clamp01(alpha)); }
            else { block.SetColor("_Tint",new Color(1,1,1,Mathf.Clamp01(alpha*color.a)));block.SetFloat("_Intensity",1.1f); }
            line.SetPropertyBlock(block);
        }
    }
}
