using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // An arrow of starlight: one shared additive mesh, tip at the origin, flying toward +Z.
    internal static class StarArrow
    {
        internal const float Length=1.05f;
        static Mesh mesh;
        static readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        static readonly int TintId=Shader.PropertyToID("_Tint"),IntensityId=Shader.PropertyToID("_Intensity");

        internal static Transform Create(Transform parent,Color tint)
        {
            var go=new GameObject("Star arrow"){layer=2};go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=Mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=EnemyVfxKit.Streak;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            Light(renderer,tint,1);
            return go.transform;
        }
        // Crossed additive ribbons wash pale tints out to white: the light itself is drawn deeper.
        internal static Color Deep(Color c) => new Color(c.r*c.r,c.g*c.g,c.b*c.b,c.a);
        internal static void Light(Renderer renderer,Color tint,float intensity)
        {
            renderer.GetPropertyBlock(block);block.SetColor(TintId,Deep(tint));block.SetFloat(IntensityId,intensity);renderer.SetPropertyBlock(block);
        }
        static Mesh Mesh
        {
            get
            {
                if(mesh) return mesh;
                var v=new List<Vector3>();var uv=new List<Vector2>();var c=new List<Color>();var t=new List<int>();
                void Quad(Vector3 a0,Vector3 a1,Vector3 b0,Vector3 b1,float u0,float u1,Color near,Color far)
                {
                    int i=v.Count;
                    v.Add(a0);v.Add(a1);v.Add(b0);v.Add(b1);
                    uv.Add(new Vector2(0,u0));uv.Add(new Vector2(0,u1));uv.Add(new Vector2(1,u0));uv.Add(new Vector2(1,u1));
                    c.Add(near);c.Add(near);c.Add(far);c.Add(far);
                    t.AddRange(new[]{i,i+1,i+2,i+2,i+1,i+3});
                }
                Color full=Color.white,dim=new Color(1,1,1,.35f);
                // Shaft: three crossed ribbons, soft across their width.
                for(int k=0;k<3;k++)
                {
                    float a=k*Mathf.PI/3;Vector3 side=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*.028f;
                    Quad(-side+Vector3.back*.14f,side+Vector3.back*.14f,-side+Vector3.back*Length,side+Vector3.back*Length,0,1,full,dim);
                }
                // Head: a four-sided crystal.
                for(int k=0;k<4;k++)
                {
                    float a=k*Mathf.PI/2,b=a+Mathf.PI/2;
                    Vector3 p=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*.062f+Vector3.back*.2f,q=new Vector3(Mathf.Cos(b),Mathf.Sin(b),0)*.062f+Vector3.back*.2f;
                    Quad(Vector3.zero,Vector3.zero,p,q,.5f,.5f,full,dim);
                    Quad(p,q,Vector3.back*.3f,Vector3.back*.3f,.5f,.5f,dim,full);
                }
                // Fletching: three swept feathers of light.
                for(int k=0;k<3;k++)
                {
                    float a=k*Mathf.PI*2/3;Vector3 side=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                    Quad(Vector3.back*.78f,Vector3.back*.8f,side*.11f+Vector3.back*(Length-.02f),Vector3.back*(Length-.02f),.5f,.35f,dim,new Color(1,1,1,.7f));
                }
                mesh=new Mesh{name="Star arrow",hideFlags=HideFlags.HideAndDontSave};
                mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetColors(c);mesh.SetTriangles(t,0);mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    // One-shot effects of the bow and gun specials.
    internal static class BowVfx
    {
        internal static Transform Root => SectorWorld.Instance ? SectorWorld.Instance.EffectsRoot : null;
        static readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        internal static void Paint(LineRenderer line,Color color,float alpha,float intensity=.8f)
        {
            line.enabled=alpha>.003f;if(!line.enabled) return;
            line.startColor=line.endColor=StarArrow.Deep(color);
            line.GetPropertyBlock(block);block.SetColor("_Tint",new Color(1,1,1,Mathf.Clamp01(alpha*color.a)));block.SetFloat("_Intensity",intensity);line.SetPropertyBlock(block);
        }

        // Кометная метка: the smouldering mark bursts.
        internal static void Blast(Vector3 center,float radius,Color tint)
        {
            if(!EnemyVfxKit.Near(center,70)) return;
            Color hot=Color.Lerp(tint,new Color(1,.95f,.7f),.7f);
            FirearmFlash.Play(center,Vector3.up,tint,radius*1.3f,.32f,ring:radius,ringWidth:.14f);
            FirearmFlash.Play(center,Vector3.forward,hot,radius*.6f,.2f,ring:radius*.7f,ringWidth:.06f);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,34,center,Vector3.up*.3f,1,new Vector2(8,20),new Vector2(.18f,.45f),new Vector2(.03f,.08f),hot,tint);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,26,center,Vector3.up,1,new Vector2(.6f,3.5f),new Vector2(.4f,1.1f),new Vector2(.06f,.16f),tint,hot,.4f);
            EnemyVfxKit.GroundGlow(center,radius*.8f,tint,.9f);
        }
        // III Колодец: the hero shoots up out of a well of light.
        internal static void Leap(Vector3 feet,Color tint)
        {
            if(!EnemyVfxKit.Near(feet,70)) return;
            Vector3 ground=EnemyVfxKit.Surface(feet,.08f);
            FirearmFlash.Play(ground,Vector3.up,tint,2.4f,.35f,ring:2.4f,ringWidth:.1f,implode:true);
            EnemyVfxKit.GroundGlow(ground,1.7f,tint,1.1f);
            int count=Mathf.RoundToInt(30*EnemyVfxKit.Budget);
            for(int i=0;i<count;i++)
            {
                float a=i*2.39996f,r=Random.Range(.5f,1.6f);
                Vector3 off=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
                EnemyVfxKit.Emit(i%3==0 ? EnemyVfxKit.Fx.Spark : EnemyVfxKit.Fx.Mote,ground+off,Vector3.up*Random.Range(5f,12f)-off*1.4f,Random.Range(.3f,.6f),Random.Range(.04f,.1f),Color.Lerp(tint,Color.white,Random.value*.6f));
            }
        }
        // III Погоня: the spent dash flies back from the prey into the hero.
        internal static void Return(Vector3 from,Transform hero,Color tint)
        {
            if(hero && EnemyVfxKit.Near(from,60)) ReturnStar.Play(from,hero,tint);
        }
        // Картечь · Отбой: a wall of air and light sweeps the fan.
        internal static void Repel(Vector3 origin,Vector3 direction,float reach,float angle,Color tint)
        {
            if(!EnemyVfxKit.Near(origin,60)) return;
            RepelWave.Play(origin,direction,reach,angle,tint);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,10,EnemyVfxKit.Surface(origin+direction*1.2f,.2f),direction,.8f,new Vector2(2,6),new Vector2(.4f,.8f),new Vector2(.3f,.7f),
                new Color(.4f,.34f,.36f,.35f),new Color(.24f,.2f,.24f,.2f),.8f);
        }
        internal static void Echo(AstralPlayer player,Vector3 eye,Vector3 facing,float life,Color tint) => StarEcho.Play(player,eye,facing,life,tint);
        internal static void EchoFires(AstralPlayer player,Vector3 facing) => StarEcho.Fire(player,facing);

        // A ring (or the long strip of Заграждение) laid over the relief.
        internal static void Outline(LineRenderer line,BowZoneKind kind,Vector3 point,Vector3 facing,float scale,float lift=.1f,float turn=0)
        {
            const int n=48;
            line.loop=true;line.positionCount=n;
            Vector3 side=Vector3.Cross(Vector3.up,facing);
            float radius=(kind==BowZoneKind.Glade ? BowRules.GladeRadius : BowRules.HailRadius)*scale;
            float half=BowRules.BarrierLength*.5f*scale,wide=BowRules.BarrierWidth*.5f*scale;
            for(int i=0;i<n;i++)
            {
                float a=i/(float)n*Mathf.PI*2+turn;
                Vector3 p=kind!=BowZoneKind.Barrier ? new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius :
                    // A capsule along the strip.
                    side*(Mathf.Sign(Mathf.Cos(a))*(half-wide)+Mathf.Cos(a)*wide)+facing*(Mathf.Sin(a)*wide);
                line.SetPosition(i,Ground(point+p,point.y,lift));
            }
        }
        internal static Vector3 Ground(Vector3 point,float reference,float lift)
        {
            // Zones also land on platforms, so the terrain is only trusted near the zone's own height.
            Vector3 surface=EnemyVfxKit.Surface(point,lift);
            return Mathf.Abs(surface.y-reference)<1.6f ? surface : new Vector3(point.x,reference+lift,point.z);
        }
    }

    internal sealed class ReturnStar : MonoBehaviour
    {
        Transform hero;Vector3 from,bend;Color tint;float born;
        EnemyVfxKit.Halo core;LineRenderer trail;
        internal static void Play(Vector3 from,Transform hero,Color tint)
        {
            var go=new GameObject("Returned dash"){layer=2};go.transform.SetParent(BowVfx.Root,false);
            var e=go.AddComponent<ReturnStar>();
            e.hero=hero;e.from=from;e.tint=tint;e.born=Time.time;e.bend=Vector3.up*1.8f+Random.insideUnitSphere;
            e.core=new EnemyVfxKit.Halo("Core",go.transform);e.trail=EnemyVfxKit.Ribbon("Trail",go.transform,10);
            e.trail.widthMultiplier=.16f;e.trail.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(1,0));
        }
        Vector3 At(float t)
        {
            t=Mathf.Clamp01(t);Vector3 to=hero.position+Vector3.up;
            return Vector3.Lerp(from,to,t)+bend*(4*t*(1-t)*.5f);
        }
        void Update()
        {
            float t=(Time.time-born)/.38f;
            if(!hero || t>=1)
            {
                if(hero) FirearmFlash.Play(hero.position+Vector3.up,Vector3.up,tint,1.7f,.28f,ring:1.2f,ringWidth:.06f);
                Destroy(gameObject);return;
            }
            t*=t;
            core.Show(At(t),.55f,Color.Lerp(tint,Color.white,.5f),1.6f);
            for(int i=0;i<10;i++) trail.SetPosition(i,At(t-i*.035f));
            BowVfx.Paint(trail,tint,1);
        }
        void OnDestroy() => core?.Destroy();
    }

    internal sealed class RepelWave : MonoBehaviour
    {
        const int Points=26;
        Vector3 origin,direction;float reach,angle,born;Color tint;
        readonly LineRenderer[] arcs=new LineRenderer[3];
        internal static void Play(Vector3 origin,Vector3 direction,float reach,float angle,Color tint)
        {
            var go=new GameObject("Repel wave"){layer=2};go.transform.SetParent(BowVfx.Root,false);
            var e=go.AddComponent<RepelWave>();
            e.origin=origin;e.direction=direction.normalized;e.reach=reach;e.angle=angle;e.tint=tint;e.born=Time.time;
            for(int i=0;i<3;i++)
            {
                e.arcs[i]=EnemyVfxKit.Ribbon("Arc "+i,go.transform,Points);
                e.arcs[i].widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.5f,1),new Keyframe(1,0));
            }
            e.Update();
        }
        void Update()
        {
            float t=(Time.time-born)/.34f;
            if(t>=1) { Destroy(gameObject);return; }
            for(int k=0;k<3;k++)
            {
                float own=Mathf.Clamp01(t*1.15f-k*.09f),r=reach*VfxMotion.EaseOut(own);
                for(int i=0;i<Points;i++)
                {
                    float a=Mathf.Lerp(-angle,angle,i/(Points-1f));
                    arcs[k].SetPosition(i,origin+Quaternion.AngleAxis(a,Vector3.up)*direction*r+Vector3.down*(.35f*k));
                }
                arcs[k].widthMultiplier=Mathf.Lerp(.5f,.12f,own)*(k==1 ? 1.3f : .8f);
                BowVfx.Paint(arcs[k],k==1 ? Color.Lerp(tint,Color.white,.4f) : tint,own<=0 ? 0 : (1-own)*(k==1 ? .9f : .55f));
            }
        }
    }

    // Шквал: the hero's star double, left where the dash began. It fires once with the hero, then scatters.
    internal sealed class StarEcho : MonoBehaviour
    {
        static readonly Dictionary<AstralPlayer,StarEcho> live=new Dictionary<AstralPlayer,StarEcho>();
        AstralPlayer player;Vector3 eye,facing;Color tint;float born,life,firedAt=-1,nextMote;
        EnemyVfxKit.Halo body,core,left,right;
        readonly LineRenderer[] orbits=new LineRenderer[2];
        LineRenderer barrel;
        internal static void Play(AstralPlayer player,Vector3 eye,Vector3 facing,float life,Color tint)
        {
            if(live.TryGetValue(player,out var old) && old) Destroy(old.gameObject);
            var go=new GameObject("Star echo"){layer=2};go.transform.SetParent(BowVfx.Root,false);
            var e=go.AddComponent<StarEcho>();
            e.player=player;e.eye=eye;e.facing=Flat(facing);e.life=life;e.tint=tint;e.born=Time.time;
            e.body=new EnemyVfxKit.Halo("Body",go.transform);e.core=new EnemyVfxKit.Halo("Core",go.transform);
            e.left=new EnemyVfxKit.Halo("Eye",go.transform);e.right=new EnemyVfxKit.Halo("Eye",go.transform);
            for(int i=0;i<2;i++) { e.orbits[i]=EnemyVfxKit.Ribbon("Outline "+i,go.transform,40);e.orbits[i].loop=true;e.orbits[i].widthMultiplier=.045f; }
            e.barrel=EnemyVfxKit.Ribbon("Barrel",go.transform,2);e.barrel.widthMultiplier=.11f;
            live[player]=e;
            FirearmFlash.Play(eye,Vector3.up,tint,1.6f,.25f,ring:1.1f,ringWidth:.05f,implode:true);
            e.Update();
        }
        internal static void Fire(AstralPlayer player,Vector3 facing)
        {
            if(!live.TryGetValue(player,out var e) || !e) return;
            e.facing=facing.normalized;e.firedAt=Time.time;
            FirearmRoundVfx.MuzzleFlash(player,FirearmRound.Tempest,e.eye+e.facing*.6f,e.facing,e.tint,false);
        }
        static Vector3 Flat(Vector3 v) { v.y=0;return v.sqrMagnitude>.01f ? v.normalized : Vector3.forward; }
        void Update()
        {
            float age=Time.time-born;
            float alpha=firedAt>=0 ? 1-Mathf.Clamp01((Time.time-firedAt-.22f)/.3f) : Mathf.Clamp01(age*7)*Mathf.Clamp01((life-age)*4);
            if(alpha<=0 && age>.1f || !player) { Destroy(gameObject);return; }
            Vector3 center=eye+Vector3.down*.15f,side=Vector3.Cross(Vector3.up,Flat(facing));
            float breathe=1+Mathf.Sin(age*9)*.03f;
            Color hot=Color.Lerp(tint,Color.white,.6f);
            body.Show(center,1.9f*breathe,tint,.18f*alpha);core.Show(center,.6f,tint,.12f*alpha);
            Vector3 face=center+Flat(facing)*.45f+Vector3.up*.1f;
            left.Show(face-side*.16f,.2f,Color.white,1.4f*alpha);right.Show(face+side*.16f,.2f,Color.white,1.4f*alpha);
            for(int k=0;k<2;k++)
            {
                for(int i=0;i<40;i++)
                {
                    float a=i/40f*Mathf.PI*2;
                    Vector3 across=k==0 ? side : Flat(facing);
                    float wobble=1+Mathf.Sin(a*3+age*5+k)*.035f;
                    orbits[k].SetPosition(i,center+(across*Mathf.Cos(a)*.66f+Vector3.up*Mathf.Sin(a)*.6f)*breathe*wobble);
                }
                BowVfx.Paint(orbits[k],tint,(k==0 ? .9f : .4f)*alpha);
            }
            Vector3 grip=eye+side*.36f+facing*.25f;
            barrel.SetPosition(0,grip);barrel.SetPosition(1,grip+facing*.75f);BowVfx.Paint(barrel,hot,.8f*alpha);
            if(Time.time>=nextMote)
            {
                nextMote=Time.time+(PlanetVfxStyle.Reduced ? .2f : .045f);
                Vector3 off=Random.onUnitSphere*.62f;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,center+off,off*.5f+Vector3.up*.5f,.5f,Random.Range(.03f,.07f),Color.Lerp(tint,Color.white,Random.value*.6f)*new Color(1,1,1,alpha));
            }
        }
        void OnDestroy()
        {
            body?.Destroy();core?.Destroy();left?.Destroy();right?.Destroy();
            if(!ReferenceEquals(player,null) && live.TryGetValue(player,out var e) && e==this) live.Remove(player);
        }
    }

    // Arrow hail. The server sends the waves; the arrows of each wave are already falling when its damage lands.
    internal sealed class BowZoneVfx : MonoBehaviour
    {
        static readonly Dictionary<long,BowZoneVfx> live=new Dictionary<long,BowZoneVfx>();
        static long Key(AstralPlayer owner,int id) => ((long)owner.NetworkObjectId<<32)|(uint)id;
        const float Fall=.26f,Height=13;
        sealed class Falling { public Transform Node;public Renderer Renderer;public LineRenderer Streak;public Vector3 Land,Way;public float LandAt,StayUntil;public bool Landed; }

        AstralPlayer owner;long key;BowZoneKind kind;Color tint;
        Vector3 point,target,facing;
        float born,ends,nextLaunch;int wavesLeft;
        int floor;
        LineRenderer outline,inner,gate;
        EnemyVfxKit.Halo sky;
        readonly List<Falling> arrows=new List<Falling>();

        internal static void Open(AstralPlayer owner,int id,BowZoneKind kind,Vector3 point,Vector3 facing,float life,Color tint)
        {
            if(!owner) return;
            var go=new GameObject("Bow zone / "+kind){layer=2};go.transform.SetParent(BowVfx.Root,false);
            var e=go.AddComponent<BowZoneVfx>();
            e.owner=owner;e.key=Key(owner,id);e.kind=kind;e.tint=tint;e.point=e.target=point;e.facing=facing;
            e.born=Time.time;e.ends=e.born+life;e.nextLaunch=e.born+BowRules.ZoneDelay-Fall;
            e.wavesLeft=kind==BowZoneKind.Glade ? Mathf.RoundToInt(BowRules.GladeTime/BowRules.GladeStep) : BowRules.ZoneWaves;
            e.floor=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            e.outline=EnemyVfxKit.Ribbon("Zone outline",go.transform,48);e.inner=EnemyVfxKit.Ribbon("Zone inner",go.transform,48);e.gate=EnemyVfxKit.Ribbon("Star gate",go.transform,48);
            e.sky=new EnemyVfxKit.Halo("Star gate light",go.transform);
            live[e.key]=e;
        }
        internal static void Wave(AstralPlayer owner,int id,Vector3 point)
        {
            if(!owner || !live.TryGetValue(Key(owner,id),out var e) || !e) return;
            e.target=point;
            if(EnemyVfxKit.Near(point,60)) EnemyVfxKit.GroundGlow(point,e.kind==BowZoneKind.Barrier ? BowRules.BarrierWidth : BowRules.HailRadius*.8f,e.tint*new Color(1,1,1,.6f),.4f);
        }

        Vector3 Spot()
        {
            if(kind==BowZoneKind.Barrier)
                return point+Vector3.Cross(Vector3.up,facing)*Random.Range(-.5f,.5f)*BowRules.BarrierLength+facing*Random.Range(-.45f,.45f)*BowRules.BarrierWidth;
            float a=Random.value*Mathf.PI*2,r=Mathf.Sqrt(Random.value)*(kind==BowZoneKind.Glade ? BowRules.GladeRadius : BowRules.HailRadius)*.95f;
            return point+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
        }
        void Launch(float landAt)
        {
            int count=kind==BowZoneKind.Barrier ? 15 : kind==BowZoneKind.Glade ? 6 : 11;
            if(PlanetVfxStyle.Reduced) count=Mathf.CeilToInt(count*.45f);
            for(int i=0;i<count;i++)
            {
                Falling f=null;
                foreach(var old in arrows) if(!old.Node.gameObject.activeSelf) { f=old;break; }
                if(f==null)
                {
                    f=new Falling{Node=StarArrow.Create(transform,tint),Streak=EnemyVfxKit.Ribbon("Fall",transform,2)};
                    f.Renderer=f.Node.GetComponent<Renderer>();f.Streak.widthMultiplier=.13f;
                    f.Streak.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(1,0));arrows.Add(f);
                }
                f.Node.gameObject.SetActive(true);
                f.Land=BowVfx.Ground(Spot(),point.y,0);f.Way=(Vector3.down+Random.insideUnitSphere*.12f+facing*.14f).normalized;
                f.LandAt=landAt+Random.Range(-.05f,.09f);f.Landed=false;
                f.StayUntil=f.LandAt+(kind==BowZoneKind.Barrier ? Mathf.Max(.4f,ends-f.LandAt) : .5f);
            }
        }
        void Update()
        {
            float now=Time.time;
            if(!owner || now>ends+.6f || RunDirector.Instance && floor!=RunDirector.Instance.Floor.Value.Revision) { Destroy(gameObject);return; }
            point=kind==BowZoneKind.Glade ? Vector3.MoveTowards(point,target,BowRules.GladeSpeed*1.25f*Time.deltaTime) : target;
            while(wavesLeft>0 && now>=nextLaunch)
            { wavesLeft--;Launch(nextLaunch+Fall);nextLaunch+=kind==BowZoneKind.Glade ? BowRules.GladeStep : BowRules.WaveStep; }

            float open=VfxMotion.EaseOut(Mathf.Clamp01((now-born)/.3f)),fade=Mathf.Clamp01((ends-now)*3);
            float pulse=.75f+.25f*Mathf.Sin(now*9);
            BowVfx.Outline(outline,kind,point,facing,open,.12f);
            outline.widthMultiplier=.13f;BowVfx.Paint(outline,tint,.85f*fade);
            // Before the first wave the inner line closes in: that is the moment to leave.
            float warn=Mathf.Clamp01((now-born)/BowRules.ZoneDelay);
            BowVfx.Outline(inner,kind,point,facing,warn<1 ? Mathf.Lerp(.15f,1,warn) : .8f,.1f,now*.6f);
            inner.widthMultiplier=.06f;BowVfx.Paint(inner,Color.Lerp(tint,Color.white,.4f),(warn<1 ? .9f : .4f*pulse)*fade);
            bool raining=wavesLeft>0 || now<nextLaunch+.1f;
            Vector3 above=point+Vector3.up*(Height*.62f);
            if(raining && !PlanetVfxStyle.Reduced)
            {
                BowVfx.Outline(gate,kind,point,facing,.55f*open,.1f,-now);
                for(int i=0;i<gate.positionCount;i++) { var p=gate.GetPosition(i);p.y=above.y+Mathf.Sin(i*.8f+now*4)*.08f;gate.SetPosition(i,p); }
                gate.widthMultiplier=.1f;BowVfx.Paint(gate,tint,.55f*open);
                sky.Show(above,2.6f*open,tint,.3f*pulse);
            }
            else { gate.enabled=false;sky.Hide(); }

            foreach(var f in arrows)
            {
                if(!f.Node.gameObject.activeSelf) continue;
                float t=1-(f.LandAt-now)/Fall;
                if(t<0) { f.Renderer.enabled=f.Streak.enabled=false;continue; }
                f.Renderer.enabled=true;
                // The head buries itself a little.
                Vector3 tip=f.Land+f.Way*(.22f-Height*(1-Mathf.Min(1,t)));
                f.Node.SetPositionAndRotation(tip,Quaternion.LookRotation(f.Way,Vector3.forward));
                if(t<1)
                {
                    StarArrow.Light(f.Renderer,tint,1.1f);
                    f.Streak.SetPosition(0,tip);f.Streak.SetPosition(1,tip-f.Way*3.2f);BowVfx.Paint(f.Streak,tint,.8f);continue;
                }
                f.Streak.enabled=false;
                if(!f.Landed)
                {
                    f.Landed=true;
                    if(EnemyVfxKit.Near(f.Land,40))
                    {
                        EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,3,f.Land,Vector3.up,.8f,new Vector2(2,6),new Vector2(.12f,.28f),new Vector2(.02f,.04f),Color.Lerp(tint,Color.white,.6f),tint);
                        EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,2,f.Land,Vector3.up,.7f,new Vector2(.3f,1.2f),new Vector2(.35f,.7f),new Vector2(.04f,.08f),tint,Color.white,.1f);
                    }
                }
                float left=Mathf.Clamp01((f.StayUntil-now)*3.5f);
                if(left<=0) { f.Node.gameObject.SetActive(false);continue; }
                StarArrow.Light(f.Renderer,tint,.75f*left);
            }
        }
        void OnDestroy()
        {
            sky?.Destroy();
            if(live.TryGetValue(key,out var e) && e==this) live.Remove(key);
        }
    }

    // The mark over an enemy: the beacon of Тройной залп, the prey of Погоня, the smouldering comet of the carbine.
    internal sealed class WeaponMarkVfx
    {
        readonly Transform root;
        readonly EnemyVfxKit.Halo core,glow;
        readonly LineRenderer[] arcs=new LineRenderer[4];
        float nextMote;
        internal WeaponMarkVfx()
        {
            root=new GameObject("Weapon mark"){layer=2}.transform;root.SetParent(BowVfx.Root,false);
            core=new EnemyVfxKit.Halo("Core",root);glow=new EnemyVfxKit.Halo("Glow",root);
            for(int i=0;i<4;i++) arcs[i]=EnemyVfxKit.Ribbon("Mark arc "+i,root,10);
        }
        internal bool Alive => root;
        internal void Hide() { if(root && root.gameObject.activeSelf) root.gameObject.SetActive(false); }
        internal void Destroy() { if(root) Object.Destroy(root.gameObject); }
        internal void Tick(AstralEnemy enemy,WeaponMarkKind kind,float left,Color tint)
        {
            if(!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            float now=Time.time,fade=Mathf.Clamp01(left*3);
            Vector3 center=enemy.CombatCenter;var view=Camera.main;
            Vector3 toward=view ? (view.transform.position-center).normalized : Vector3.up,side=view ? view.transform.right : Vector3.right,up=view ? view.transform.up : Vector3.up;
            float size=Mathf.Clamp(enemy.Spec.BodySize,.8f,2.4f);
            center+=toward*size*.55f;
            Color hot=Color.Lerp(tint,Color.white,.6f);
            float beat=.5f+.5f*Mathf.Sin(now*(kind==WeaponMarkKind.Comet ? 11 : 7));
            core.Show(center,(kind==WeaponMarkKind.Chase ? .22f : .4f)*(.85f+.25f*beat),hot,1.5f*fade);
            glow.Show(center,(1.1f+.4f*beat)*size*.6f,tint,(kind==WeaponMarkKind.Comet ? .7f : .4f)*fade);
            float radius=size*(kind==WeaponMarkKind.Chase ? .95f+.12f*beat : .55f),spin=now*(kind==WeaponMarkKind.Chase ? .9f : 2.4f);
            int shown=kind==WeaponMarkKind.Comet ? 0 : kind==WeaponMarkKind.Beacon ? 3 : 4;
            for(int i=0;i<4;i++)
            {
                if(i>=shown) { arcs[i].enabled=false;continue; }
                float begin=spin+i*Mathf.PI*2/shown,span=Mathf.PI*2/shown*.6f;
                for(int k=0;k<10;k++)
                {
                    float a=begin+span*k/9f;
                    arcs[i].SetPosition(k,center+(side*Mathf.Cos(a)+up*Mathf.Sin(a))*radius);
                }
                arcs[i].widthMultiplier=.07f;BowVfx.Paint(arcs[i],hot,.85f*fade);
            }
            if(now<nextMote) return;
            nextMote=now+(PlanetVfxStyle.Reduced ? .2f : kind==WeaponMarkKind.Comet ? .03f : .09f);
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,center+Random.insideUnitSphere*.18f*size,Vector3.up*Random.Range(.5f,1.8f)+Random.insideUnitSphere*.5f,Random.Range(.3f,.7f),Random.Range(.03f,.08f),Color.Lerp(tint,hot,Random.value));
        }
    }
}
