using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Shared particle layer for weapon motion: stardust shed by a moving edge, wind streaks
    // along a swing, pressure rings of a lunge and the rift of a katana blink. One lazily
    // created emitter per kind, parented to the floor's effects root and recreated with it.
    // Everything here is presentation only; damage, reach and timing live in gameplay code.
    internal static partial class WeaponSwingVfx
    {
        static ParticleSystem motes,streaks,flats,rings,flares,dust,prints;
        static Material glowMaterial,ringMaterial;
        static Texture2D glowTexture,ringTexture;
        static bool Reduced => PlanetVfxStyle.Reduced;

        static Texture2D Glow
        {
            get
            {
                if(glowTexture) return glowTexture;
                glowTexture=new Texture2D(64,64,TextureFormat.RGBA32,false){name="Swing glow",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float r=Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f))/31.5f;
                    // A hot pinpoint inside a wide soft falloff reads both up close and from the camera.
                    float a=Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1-r),2.2f)*.85f+Mathf.Exp(-r*r*40)*.6f);
                    glowTexture.SetPixel(x,y,new Color(1,1,1,a));
                }
                glowTexture.Apply(false,true);return glowTexture;
            }
        }
        static Texture2D Ring
        {
            get
            {
                if(ringTexture) return ringTexture;
                ringTexture=new Texture2D(128,128,TextureFormat.RGBA32,false){name="Swing ring",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
                for(int y=0;y<128;y++) for(int x=0;x<128;x++)
                {
                    float r=Vector2.Distance(new Vector2(x,y),new Vector2(63.5f,63.5f))/63.5f;
                    float lip=Mathf.Exp(-Mathf.Pow((r-.86f)/.055f,2));
                    float wash=Mathf.Exp(-Mathf.Pow((r-.70f)/.20f,2))*.28f*(r<.86f ? 1 : 0);
                    ringTexture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(lip+wash)*(r<1 ? 1 : 0)));
                }
                ringTexture.Apply(false,true);return ringTexture;
            }
        }
        static Material GlowMaterial
        {
            get { if(!glowMaterial) glowMaterial=new Material(CosmicVisuals.Particles){name="Swing glow",mainTexture=Glow,hideFlags=HideFlags.HideAndDontSave};return glowMaterial; }
        }
        static Material RingMaterial
        {
            get { if(!ringMaterial) ringMaterial=new Material(CosmicVisuals.Particles){name="Swing ring",mainTexture=Ring,hideFlags=HideFlags.HideAndDontSave};return ringMaterial; }
        }

        static ParticleSystem System(ref ParticleSystem field,string label,ParticleSystemRenderMode mode,Material material,int capacity,
            float gravity,float drag,AnimationCurve size,bool world3D=false)
        {
            if(field) return field;
            var go=new GameObject(label){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=1;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=capacity;main.startSpeed=0;main.gravityModifier=gravity;main.scalingMode=ParticleSystemScalingMode.Shape;
            if(world3D) main.startRotation3D=true;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            if(drag>0) { var limit=ps.limitVelocityOverLifetime;limit.enabled=true;limit.drag=drag;limit.multiplyDragByParticleSize=false;limit.multiplyDragByParticleVelocity=false; }
            var colors=ps.colorOverLifetime;colors.enabled=true;var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.06f),new GradientAlphaKey(.75f,.45f),new GradientAlphaKey(0,1)});
            colors.color=gradient;
            if(size!=null) { var sizes=ps.sizeOverLifetime;sizes.enabled=true;sizes.size=new ParticleSystem.MinMaxCurve(1,size); }
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.renderMode=mode;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=6;
            if(world3D) renderer.alignment=ParticleSystemRenderSpace.World;
            if(mode==ParticleSystemRenderMode.Stretch) { renderer.velocityScale=.042f;renderer.lengthScale=1.25f; }
            ps.Play();field=ps;return ps;
        }
        static readonly AnimationCurve Shrink=new AnimationCurve(new Keyframe(0,.55f),new Keyframe(.12f,1),new Keyframe(1,0));
        static readonly AnimationCurve Grow=new AnimationCurve(new Keyframe(0,.18f,0,3.2f),new Keyframe(1,1,0,0));
        static readonly AnimationCurve Bloom=new AnimationCurve(new Keyframe(0,.6f),new Keyframe(.25f,1),new Keyframe(1,.8f));
        static ParticleSystem Motes => System(ref motes,"Weapon stardust",ParticleSystemRenderMode.Billboard,GlowMaterial,1200,-.06f,2.6f,Shrink);
        static ParticleSystem Streaks => System(ref streaks,"Weapon wind streaks",ParticleSystemRenderMode.Stretch,GlowMaterial,600,0,5.5f,Shrink);
        static ParticleSystem GroundRings => System(ref flats,"Weapon ground rings",ParticleSystemRenderMode.HorizontalBillboard,RingMaterial,48,0,0,Grow);
        static ParticleSystem AirRings => System(ref rings,"Weapon pressure rings",ParticleSystemRenderMode.Billboard,RingMaterial,48,0,0,Grow,true);
        static ParticleSystem Flares => System(ref flares,"Weapon flares",ParticleSystemRenderMode.Billboard,GlowMaterial,96,0,0,Bloom);
        static ParticleSystem Dust => System(ref dust,"Weapon ground dust",ParticleSystemRenderMode.Billboard,GlowMaterial,320,-.02f,3.2f,
            new AnimationCurve(new Keyframe(0,.35f),new Keyframe(.3f,1),new Keyframe(1,1.25f)));

        static ParticleSystem Prints => System(ref prints,"Footfall glow prints",ParticleSystemRenderMode.HorizontalBillboard,GlowMaterial,64,0,0,
            new AnimationCurve(new Keyframe(0,.7f),new Keyframe(.15f,1),new Keyframe(1,.85f)));

        static Color Bright(Color tint,float white,float alpha) { var c=Color.Lerp(tint,Color.white,white);c.a=alpha;return c; }
        static Vector3 Flat(Vector3 v) { v.y=0;return v.sqrMagnitude>.0001f ? v.normalized : Vector3.forward; }
        static Vector3 Ground(Vector3 point,float lift=.06f) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point,lift) : point;

        // A moving cutting edge sheds stardust between two sampled positions of its tip.
        internal static void Edge(Vector3 heelFrom,Vector3 tipFrom,Vector3 heelTo,Vector3 tipTo,Color tint,float strength,float opacity)
        {
            if(opacity<=.01f) return;
            Vector3 travel=tipTo-tipFrom;float distance=travel.magnitude;
            if(distance<.012f) return;
            int count=Mathf.Clamp(Mathf.RoundToInt(distance*(Reduced ? 6 : 26)*strength),1,Reduced ? 4 : 22);
            var m=Motes;var s=Streaks;
            Vector3 along=travel/distance;
            for(int i=0;i<count;i++)
            {
                float t=Random.value,u=Mathf.Pow(Random.value,.55f);
                Vector3 heel=Vector3.Lerp(heelFrom,heelTo,t),tip=Vector3.Lerp(tipFrom,tipTo,t);
                Vector3 p=Vector3.Lerp(heel,tip,.35f+.65f*u);
                Vector3 v=along*Random.Range(.4f,1.6f)+Random.insideUnitSphere*.55f+Vector3.up*Random.Range(.05f,.4f);
                Color c=Bright(tint,Random.Range(.25f,.85f),opacity*Random.Range(.55f,1));
                m.Emit(new ParticleSystem.EmitParams{position=p,velocity=v,startLifetime=Random.Range(.28f,.62f),startSize=Random.Range(.035f,.10f)*(.8f+.4f*u),startColor=c},1);
            }
            if(Reduced) return;
            int windCount=Mathf.Clamp(Mathf.RoundToInt(distance*7*strength),1,7);
            for(int i=0;i<windCount;i++)
            {
                float t=Random.value;
                Vector3 p=Vector3.Lerp(Vector3.Lerp(heelFrom,heelTo,t),Vector3.Lerp(tipFrom,tipTo,t),Random.Range(.7f,1.05f));
                s.Emit(new ParticleSystem.EmitParams{position=p,velocity=along*Random.Range(7f,13f)*Mathf.Sqrt(strength),startLifetime=Random.Range(.09f,.16f),
                    startSize=Random.Range(.03f,.055f),startColor=Bright(tint,.6f,opacity*.85f)},1);
            }
        }

        // A complete swing whose arc is known in advance (comets, aegis, emitter forms).
        internal static void Arc(Vector3 origin,Vector3 direction,float radius,float arcDegrees,bool mirrored,Color tint,float strength,float opacity)
        {
            if(opacity<=.01f) return;
            Vector3 forward=Flat(direction),side=Vector3.Cross(Vector3.up,forward);
            int count=Reduced ? 6 : Mathf.RoundToInt(30*strength);
            var m=Motes;var s=Streaks;
            for(int i=0;i<count;i++)
            {
                float k=Random.value,angle=(-arcDegrees*.5f+k*arcDegrees)*Mathf.Deg2Rad*(mirrored ? -1 : 1);
                Vector3 radial=forward*Mathf.Cos(angle)+side*Mathf.Sin(angle);
                Vector3 tangent=(side*Mathf.Cos(angle)-forward*Mathf.Sin(angle))*(mirrored ? -1 : 1);
                float r=radius*Random.Range(.55f,1.02f);
                Vector3 p=origin+radial*r+Vector3.up*Random.Range(-.18f,.22f);
                m.Emit(new ParticleSystem.EmitParams{position=p,velocity=tangent*Random.Range(1.2f,3.2f)+radial*Random.Range(.3f,1.1f)+Vector3.up*Random.Range(.1f,.5f),
                    startLifetime=Random.Range(.3f,.6f),startSize=Random.Range(.04f,.11f),startColor=Bright(tint,Random.Range(.2f,.8f),opacity)},1);
                if(Reduced || i%3!=0) continue;
                s.Emit(new ParticleSystem.EmitParams{position=p,velocity=tangent*Random.Range(8f,14f),startLifetime=Random.Range(.08f,.14f),
                    startSize=Random.Range(.03f,.05f),startColor=Bright(tint,.65f,opacity*.8f)},1);
            }
            if(!Reduced)
            {
                Vector3 tip=origin+forward*radius*.8f;
                Flares.Emit(new ParticleSystem.EmitParams{position=tip,startLifetime=.14f,startSize=.9f*strength,startColor=Bright(tint,.45f,.32f*opacity)},1);
            }
        }

        // A lunge: the hero tears forward, leaving a pressure ring at the start, wind along the line and kicked dust.
        internal static void Lunge(Vector3 start,Vector3 aim,float distance,Color tint,float opacity)
        {
            if(opacity<=.01f || distance<.05f) return;
            Vector3 forward=aim.sqrMagnitude>.0001f ? aim.normalized : Vector3.forward,flat=Flat(forward);
            Vector3 chest=start+Vector3.up*.9f;
            var ring=AirRings;
            ring.Emit(new ParticleSystem.EmitParams{position=chest+forward*.35f,rotation3D=Quaternion.LookRotation(forward).eulerAngles,
                startLifetime=.26f,startSize=2.1f,startColor=Bright(tint,.5f,.75f*opacity)},1);
            if(!Reduced)
                ring.Emit(new ParticleSystem.EmitParams{position=chest+forward*1.1f,rotation3D=Quaternion.LookRotation(forward).eulerAngles,
                    startLifetime=.32f,startSize=1.45f,startColor=Bright(tint,.2f,.5f*opacity)},1);
            Vector3 foot=Ground(start);
            GroundRings.Emit(new ParticleSystem.EmitParams{position=foot,startLifetime=.38f,startSize=2.6f,startColor=Bright(tint,.35f,.55f*opacity)},1);
            Flares.Emit(new ParticleSystem.EmitParams{position=chest,startLifetime=.16f,startSize=1.6f,startColor=Bright(tint,.6f,.5f*opacity)},1);
            KickDust(foot,-flat,Reduced ? 4 : 14,tint,opacity);
            if(Reduced) return;
            var s=Streaks;var m=Motes;
            int lanes=Mathf.Clamp(Mathf.RoundToInt(distance*6),8,40);
            Vector3 side=Vector3.Cross(Vector3.up,flat);
            for(int i=0;i<lanes;i++)
            {
                float t=Random.value;
                Vector3 offset=side*Random.Range(-.55f,.55f)+Vector3.up*Random.Range(.25f,1.45f);
                Vector3 p=start+forward*(distance*t)+offset;
                s.Emit(new ParticleSystem.EmitParams{position=p,velocity=forward*Random.Range(16f,28f),startLifetime=Random.Range(.07f,.15f),
                    startSize=Random.Range(.035f,.06f),startColor=Bright(tint,.7f,opacity*.9f)},1);
                m.Emit(new ParticleSystem.EmitParams{position=p,velocity=-forward*Random.Range(.6f,1.8f)+Random.insideUnitSphere*.35f,startLifetime=Random.Range(.35f,.7f),
                    startSize=Random.Range(.04f,.09f),startColor=Bright(tint,Random.Range(.3f,.8f),opacity*.85f)},1);
            }
        }

        // The end of a lunge: a short forward cone of light at the blade tip.
        internal static void LungeTip(Vector3 tip,Vector3 aim,Color tint,float opacity,bool struck)
        {
            if(opacity<=.01f) return;
            Vector3 forward=aim.sqrMagnitude>.0001f ? aim.normalized : Vector3.forward;
            Flares.Emit(new ParticleSystem.EmitParams{position=tip,startLifetime=struck ? .2f : .13f,startSize=struck ? 1.4f : .85f,startColor=Bright(tint,.7f,.6f*opacity)},1);
            AirRings.Emit(new ParticleSystem.EmitParams{position=tip,rotation3D=Quaternion.LookRotation(forward).eulerAngles,startLifetime=.2f,startSize=struck ? 1.3f : .9f,
                startColor=Bright(tint,.5f,.65f*opacity)},1);
            if(Reduced) return;
            var s=Streaks;
            for(int i=0;i<(struck ? 16 : 9);i++)
            {
                Vector3 v=(forward*2.2f+Random.insideUnitSphere).normalized*Random.Range(6f,12f);
                s.Emit(new ParticleSystem.EmitParams{position=tip,velocity=v,startLifetime=Random.Range(.08f,.16f),startSize=Random.Range(.03f,.055f),startColor=Bright(tint,.75f,opacity)},1);
            }
        }

        // Katana blink: a rift opens along the route, petals of light fall from the seam and
        // both ends flare. The cut radius is shown by a brief ground ring at the exit.
        internal static void Blink(Vector3 from,Vector3 to,float cutRadius,Color tint,Color edge,float opacity)
        {
            if(opacity<=.01f) return;
            Vector3 route=to-from;float distance=route.magnitude;
            Vector3 forward=distance>.001f ? route/distance : Vector3.forward,flat=Flat(forward),side=Vector3.Cross(Vector3.up,flat);
            Vector3 a=from+Vector3.up*.9f,b=to+Vector3.up*.9f;
            var flare=Flares;
            flare.Emit(new ParticleSystem.EmitParams{position=a,startLifetime=.22f,startSize=1.9f,startColor=Bright(edge,.4f,.6f*opacity)},1);
            flare.Emit(new ParticleSystem.EmitParams{position=b,startLifetime=.30f,startSize=2.4f,startColor=Bright(edge,.6f,.7f*opacity)},1);
            AirRings.Emit(new ParticleSystem.EmitParams{position=b+forward*.3f,rotation3D=Quaternion.LookRotation(forward).eulerAngles,startLifetime=.3f,startSize=2.6f,
                startColor=Bright(edge,.5f,.7f*opacity)},1);
            GroundRings.Emit(new ParticleSystem.EmitParams{position=Ground(from),startLifetime=.34f,startSize=2.2f,startColor=Bright(tint,.3f,.45f*opacity)},1);
            GroundRings.Emit(new ParticleSystem.EmitParams{position=Ground(to),startLifetime=.42f,startSize=cutRadius*2.4f,startColor=Bright(edge,.3f,.5f*opacity)},1);
            KickDust(Ground(to),flat,Reduced ? 4 : 12,tint,opacity);
            if(Reduced) return;
            int count=Mathf.Clamp(Mathf.RoundToInt(distance*14),20,140);
            var m=Motes;var s=Streaks;
            for(int i=0;i<count;i++)
            {
                float t=Random.value;
                Vector3 p=Vector3.Lerp(a,b,t)+side*Random.Range(-.18f,.18f)+Vector3.up*Random.Range(-.12f,.16f);
                Color c=Bright(Color.Lerp(tint,edge,Random.value),Random.Range(.2f,.8f),opacity);
                // The seam "bleeds" sideways: petals drift out of the cut and sink slowly.
                Vector3 v=side*Random.Range(-1.6f,1.6f)+Vector3.down*Random.Range(.05f,.45f)+forward*Random.Range(-.3f,.9f);
                m.Emit(new ParticleSystem.EmitParams{position=p,velocity=v,startLifetime=Random.Range(.45f,.95f),startSize=Random.Range(.04f,.12f),startColor=c},1);
                if(i%3!=0) continue;
                s.Emit(new ParticleSystem.EmitParams{position=p,velocity=forward*Random.Range(18f,32f),startLifetime=Random.Range(.06f,.13f),
                    startSize=Random.Range(.03f,.05f),startColor=Bright(edge,.8f,opacity)},1);
            }
            // Two crossing slashes of wind at the exit sell the cut through everything on the route.
            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector3 slash=(side*sign+Vector3.up*.55f).normalized;
                for(int i=0;i<10;i++)
                {
                    float u=(i/9f-.5f)*2;
                    Vector3 p=b+slash*u*cutRadius*.8f-forward*.4f;
                    s.Emit(new ParticleSystem.EmitParams{position=p,velocity=(forward*.4f+Vector3.Cross(slash,forward)*sign).normalized*Random.Range(9f,14f),
                        startLifetime=Random.Range(.08f,.14f),startSize=.045f,startColor=Bright(edge,.8f,opacity*.9f)},1);
                }
            }
        }

        // Heavy contact of a hammer-like swing with the air: a short pressure halo.
        internal static void Pressure(Vector3 point,Vector3 normal,Color tint,float size,float opacity)
        {
            if(opacity<=.01f || Reduced) return;
            Vector3 n=normal.sqrMagnitude>.001f ? normal.normalized : Vector3.up;
            AirRings.Emit(new ParticleSystem.EmitParams{position=point,rotation3D=Quaternion.LookRotation(n).eulerAngles,startLifetime=.22f,startSize=size,startColor=Bright(tint,.45f,.5f*opacity)},1);
        }

        // A footfall of the nebula hero: a soft print of its light, a small ripple and rising motes.
        // `weight` is about 1 for a run step and up to 3 for a heavy landing.
        internal static void Footfall(Vector3 point,Vector3 normal,Color tint,Color soil,float weight)
        {
            if(Reduced) return;
            Vector3 n=normal.sqrMagnitude>.01f ? normal.normalized : Vector3.up;
            Vector3 at=point+n*.035f;
            Color glow=Bright(tint,.35f,Mathf.Clamp01(.22f+.08f*weight));
            Prints.Emit(new ParticleSystem.EmitParams{position=at,startLifetime=.75f+.25f*weight,startSize=.42f+.22f*weight,startColor=glow},1);
            GroundRings.Emit(new ParticleSystem.EmitParams{position=at,startLifetime=.3f+.08f*weight,startSize=.7f+.55f*weight,
                startColor=Bright(Color.Lerp(tint,soil,.3f),.4f,Mathf.Clamp01(.28f+.12f*weight))},1);
            var m=Motes;
            int count=Mathf.RoundToInt(2+2*weight);
            for(int i=0;i<count;i++)
            {
                float a=Random.value*Mathf.PI*2;
                Vector3 radial=Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),n).normalized;
                m.Emit(new ParticleSystem.EmitParams{position=at+radial*Random.Range(.05f,.2f)*weight,
                    velocity=radial*Random.Range(.2f,.7f)*weight+n*Random.Range(.5f,1.3f),startLifetime=Random.Range(.4f,.8f),
                    startSize=Random.Range(.03f,.07f),startColor=Bright(tint,Random.Range(.4f,.8f),Random.Range(.5f,.85f))},1);
            }
            if(weight>1.4f) KickDust(point,Vector3.zero,Mathf.RoundToInt(4*weight),soil,.9f);
        }

        internal static void KickDust(Vector3 ground,Vector3 away,int count,Color tint,float opacity)
        {
            if(count<=0 || opacity<=.01f) return;
            var d=Dust;
            Color soil=Color.Lerp(new Color(.52f,.45f,.6f),tint,.25f);
            for(int i=0;i<count;i++)
            {
                float a=Random.value*Mathf.PI*2;
                Vector3 radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Vector3 v=(radial*.8f+away*.9f)*Random.Range(.8f,2.6f)+Vector3.up*Random.Range(.4f,1.4f);
                Color c=soil;c.a=opacity*Random.Range(.25f,.5f);
                d.Emit(new ParticleSystem.EmitParams{position=ground+radial*Random.Range(.05f,.35f)+Vector3.up*.08f,velocity=v,
                    startLifetime=Random.Range(.45f,.85f),startSize=Random.Range(.22f,.45f),startColor=c},1);
            }
        }
    }

    // Follows the tip of one live weapon and sheds stardust while the edge is fast enough.
    internal sealed class SwingEdgeTracker
    {
        Vector3 heel,tip;
        int sequence=int.MinValue;
        float lastTime;
        bool valid;
        public void Reset() { valid=false;sequence=int.MinValue; }
        public void Sample(int stroke,Vector3 newHeel,Vector3 newTip,bool active,Color tint,float strength,float opacity)
        {
            float now=Time.time;
            if(!active || stroke!=sequence || now-lastTime>.12f) valid=false;
            sequence=stroke;lastTime=now;
            if(!active) return;
            if(valid && (newTip-tip).sqrMagnitude<9) WeaponSwingVfx.Edge(heel,tip,newHeel,newTip,tint,strength,opacity);
            heel=newHeel;tip=newTip;valid=true;
        }
    }
}
