using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The blight takes its own god. The bell tears off, falls and rings; mushrooms overgrow him out of his own skin
    // while he shakes; he bursts, the bell shatters, and mycelium runs out over the floor in every direction, flowers
    // and crumbles to dust. Lives on its own object after the enemy despawned. Presentation only.
    internal sealed class CibariusDeath : MonoBehaviour
    {
        const float BellOff=.9f,BurstAt=3.5f,Length=10;
        sealed class Sprout { public Transform T;public Renderer R;public float Born,Size; }
        sealed class Runner { public LineRenderer Line;public Vector3[] Points;public float Born,Speed,Width; }
        CibariusRig rig;CibariusArenaVisual arena;CibariusPose pose;
        Vector3 blow,bellAt,bellFrom,bellSpeed;Quaternion bellTilt=Quaternion.identity;Vector3 bellSpin;
        readonly List<Sprout> sprouts=new List<Sprout>();readonly List<Runner> runners=new List<Runner>();
        readonly System.Random random=new System.Random(91);
        Material threads;MaterialPropertyBlock block;Light flash;
        float t,nextSprout;int bounces;bool burst,torn;
        float R(float a,float b) => a+(float)random.NextDouble()*(b-a);

        internal void Begin(CibariusRig rig,CibariusArenaVisual arena,CibariusPose pose,Vector3 blow)
        {
            this.rig=rig;this.arena=arena;this.pose=pose;blow.y=0;this.blow=blow.sqrMagnitude>1e-4f ? blow.normalized : Vector3.forward;block=new MaterialPropertyBlock();
            threads=CibariusArenaVisual.Blight(CibariusArenaVisual.Thread,CibariusArenaVisual.Hypha);
            flash=new GameObject("Cibarius death light").AddComponent<Light>();flash.transform.SetParent(transform,false);flash.transform.localPosition=Vector3.up*4;
            flash.type=LightType.Point;flash.color=new Color(.75f,1,.5f);flash.range=24;flash.intensity=0;flash.shadows=LightShadows.None;
            bellFrom=rig.BellTop;CibariusAudio.At(CibariusAudio.Bell,rig.BellCenter,1.1f,.62f);CibariusAudio.At(CibariusAudio.Thud,transform.position+Vector3.up,1,.7f);
            pose.Shift=new Vector3(pose.Shift.x,Mathf.Min(0,pose.Shift.y),pose.Shift.z);
            for(int i=0;i<3;i++) { pose.Foot[i]=CibariusArenaVisual.OnFloor(pose.Planted[i] ? pose.Foot[i] : rig.Rest(i));pose.Planted[i]=true; }
        }

        void LateUpdate()
        {
            float dt=Time.deltaTime;t+=dt;
            if(rig==null || t>Length) { Destroy(gameObject);return; }
            arena?.Close(0);arena?.Tick(dt);
            Bell(dt);
            if(!burst) Wither(dt);
            if(t>=BurstAt && !burst) Burst();
            flash.intensity=burst ? Mathf.MoveTowards(flash.intensity,0,dt*9) : Mathf.Pow(t/BurstAt,3)*(2.5f+2*Mathf.PerlinNoise(t*26,2));
            Overgrow();Run(dt);
        }

        // He shakes harder and harder, sinks on his supports and goes out, part by part.
        void Wither(float dt)
        {
            float k=Mathf.Clamp01(t/BurstAt),shake=2+13*k*k,near=1-Mathf.Exp(-dt*9);
            Vector3 noise=new Vector3(Mathf.PerlinNoise(t*14,1)-.5f,0,Mathf.PerlinNoise(t*15,7)-.5f)*2;
            pose.Lean=Vector3.Lerp(pose.Lean,blow*(12*Mathf.Exp(-t*1.4f)+3)+noise*shake,near);
            pose.CapSkew=Vector3.Lerp(pose.CapSkew,new Vector3(Mathf.Sin(t*23),0,Mathf.Cos(t*19))*shake*.8f-blow*8*Mathf.Exp(-t),near);
            pose.Shift=Vector3.Lerp(pose.Shift,new Vector3(0,-.5f-1.1f*k+.1f*Mathf.Sin(t*33)*k,0),near);
            for(int i=0;i<3;i++) { pose.Rim[i]=Mathf.Lerp(pose.Rim[i],22*k+9*Mathf.Sin(t*27+i*2)*k,near);pose.Bulge[i]=.6f*k+.1f*Mathf.Sin(t*17+i*2); }
            pose.Twist=Mathf.Sin(t*11)*9*k;pose.PlateOpen=20+45*k;pose.PlateTwitch=10*Mathf.Sin(t*47)*k;pose.CapSwell=.02f+.16f*k*k;pose.CapLift=.12f*Mathf.Sin(t*29)*k;pose.Heat=Mathf.MoveTowards(pose.Heat,0,dt);
            float flicker=Mathf.PerlinNoise(t*19,3)>.42f ? 1 : .2f;
            for(int i=0;i<5;i++) pose.Glow[i]=(1+6*k*k)*flicker;
            rig.Apply(pose);
            if(t>.5f && t>=nextSprout)
            {
                nextSprout=t+Mathf.Lerp(.07f,.018f,k);rig.Skin(random,random.NextDouble()<.45,out var at,out var up);
                var go=new GameObject("Death growth"){layer=2};go.transform.SetParent(transform,true);go.transform.SetPositionAndRotation(at-up*.06f,Quaternion.FromToRotation(Vector3.up,(up+Vector3.up*.3f).normalized));
                go.transform.localScale=Vector3.zero;go.AddComponent<MeshFilter>().sharedMesh=CibariusFungi.Shape(CibariusFungi.Kind.Tuft,sprouts.Count);var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=CibariusFungi.Material;
                sprouts.Add(new Sprout{T=go.transform,R=r,Born=t,Size=R(.4f,1.05f)});arena?.Cloud(at,1,1.6f,new Color(.4f,.5f,.14f,.4f),1.1f);arena?.Motes(at,3,2,CibariusArenaVisual.Spore,.2f);
                if(sprouts.Count%9==0) CibariusAudio.At(CibariusAudio.Burst,at,.35f,R(1.1f,1.6f));
            }
        }

        // The cord snaps; the bell falls, bounces, rolls over and lies there until he bursts.
        void Bell(float dt)
        {
            if(t<BellOff) { pose.BellLower=Mathf.MoveTowards(pose.BellLower,0,dt*3);pose.BellRattle=14*t;bellFrom=rig.BellTop;return; }
            if(!torn)
            {
                torn=true;bellAt=bellFrom;bellTilt=Quaternion.identity;Vector3 side=rig.BellSide;bellSpeed=side*1.9f+Vector3.up*1.2f;bellSpin=Vector3.Cross(Vector3.up,side)*70;
                CibariusAudio.At(CibariusAudio.Snap,bellAt,1,.8f);arena?.Motes(bellAt,20,4,CibariusArenaVisual.Amber);
            }
            if(burst) return;
            bellSpeed+=Vector3.down*13*dt;bellAt+=bellSpeed*dt;bellTilt=Quaternion.AngleAxis(bellSpin.magnitude*dt,bellSpin.sqrMagnitude>1 ? bellSpin.normalized : Vector3.up)*bellTilt;
            Vector3 low=bellAt+bellTilt*Vector3.down*rig.BellLength;float floor=CibariusArenaVisual.OnFloor(bellAt).y,lowest=Mathf.Min(low.y,bellAt.y-.35f);
            if(lowest<floor+.1f)
            {
                bellAt.y+=floor+.1f-lowest;
                if(bellSpeed.y<-1.2f)
                {
                    bounces++;CibariusAudio.At(CibariusAudio.Bell,bellAt,1.1f/bounces,.5f+.12f*bounces);CibariusAudio.Shake(.12f/bounces,.3f,bellAt,20);arena?.Dust(low,20/bounces,5);arena?.Chips(low,14/bounces,5,CibariusArenaVisual.Amber);
                    bellSpeed=new Vector3(bellSpeed.x*.6f,-bellSpeed.y*.38f,bellSpeed.z*.6f);
                }
                else bellSpeed=Vector3.zero;
                // It goes over on its side.
                Vector3 axis=bellTilt*Vector3.down;bellSpin=Mathf.Abs(axis.y)>.12f ? bellSpin.normalized*110 : Vector3.zero;
            }
            pose.BellLower=1;pose.BellLowTop=bellAt;pose.BellLowTilt=bellTilt;pose.BellRattle=0;pose.BellSway=Vector3.zero;
        }

        void Burst()
        {
            burst=true;Vector3 p=transform.position,bell=rig.BellCenter;flash.intensity=5.5f;
            rig.Model.gameObject.SetActive(false);foreach(var s in sprouts) s.T.gameObject.SetActive(false);
            CibariusAudio.At(CibariusAudio.Crash,bell,1.2f,.8f);CibariusAudio.At(CibariusAudio.Burst,p+Vector3.up*4,1.2f,.4f);CibariusAudio.At(CibariusAudio.Bell,p+Vector3.up*4,1.1f,.4f);CibariusAudio.Shake(.32f,1,p,36);
            if(arena!=null)
            {
                arena.Chips(bell,90,10,CibariusArenaVisual.Amber);arena.Motes(bell,60,8,CibariusArenaVisual.Amber);
                for(int i=1;i<7;i++) { arena.Cloud(p+Vector3.up*i,14,9,new Color(.4f,.5f,.14f,.6f),3.2f);arena.Motes(p+Vector3.up*i,45,12,CibariusArenaVisual.Spore,1.4f);arena.Chips(p+Vector3.up*i,24,11,new Color(.32f,.22f,.15f)); }
                arena.Stain(p,9,6);
                // Where he stood a fairy ring comes up, one circle after another.
                for(int i=0;i<3;i++) arena.Grow(CibariusFungi.Kind.Ring,p,new Vector3(2.4f+i*2.3f,3.4f-i*.5f,2.4f+i*2.3f),5.4f-i*.4f,.25f+i*.3f,.5f);
                arena.Grow(CibariusFungi.Kind.Patch,p,Vector3.one*2.1f,5.2f,.15f,.6f);
            }
            for(int i=0;i<26;i++)
            {
                float a=i*Mathf.PI*2/26+R(-.12f,.12f);Vector3 d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));Thread(p+d*R(.4f,1.5f),d,R(6,14),t+R(0,.3f),0);
            }
        }
        // A strand crawling over the floor, bending as it likes, sometimes forking, sometimes flowering.
        void Thread(Vector3 p,Vector3 d,float length,float born,int depth)
        {
            int n=Mathf.Max(4,Mathf.RoundToInt(length/.45f));var points=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                points[i]=CibariusArenaVisual.OnFloor(p,.08f+.1f*Mathf.PerlinNoise(p.x*.7f,p.z*.7f));d=Quaternion.AngleAxis(R(-34,34),Vector3.up)*d;p+=d*.45f;float at=born-t+i*.45f/7;
                if(depth<2 && i>3 && random.NextDouble()<.06) Thread(p,Quaternion.AngleAxis(R(35,80)*(random.Next(2)*2-1),Vector3.up)*d,length*R(.35f,.6f),born+i*.45f/7,depth+1);
                if(random.NextDouble()<.05) arena?.Grow(CibariusFungi.Kind.Patch,points[i],Vector3.one*R(.35f,.95f),Mathf.Max(1.5f,R(3.2f,5)-at),at+.1f,.3f);
            }
            var line=new GameObject("Death mycelium"){layer=2}.AddComponent<LineRenderer>();line.transform.SetParent(transform,true);line.useWorldSpace=true;line.sharedMaterial=threads;line.textureMode=LineTextureMode.Tile;
            line.positionCount=1;line.numCornerVertices=2;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.2f));
            runners.Add(new Runner{Line=line,Points=points,Born=born,Speed=R(6,8.5f),Width=depth==0 ? R(.35f,.55f) : R(.16f,.3f)});
        }
        void Run(float dt)
        {
            foreach(var r in runners)
            {
                float age=t-r.Born;r.Line.enabled=age>0;if(age<=0) continue;
                int shown=Mathf.Clamp(Mathf.CeilToInt(age*r.Speed/.45f),1,r.Points.Length);
                if(r.Line.positionCount!=shown) { r.Line.positionCount=shown;for(int i=0;i<shown;i++) r.Line.SetPosition(i,r.Points[i]); }
                float gone=Mathf.Clamp01((t-(Length-3.2f))/2.4f),fresh=Mathf.Clamp01(1.5f-age*.7f);
                Color c=Color.white;c.a=1-gone;r.Line.startColor=r.Line.endColor=c;r.Line.widthMultiplier=r.Width*(1-.8f*gone)*(1+.6f*fresh);
                if(gone>0 && gone<1 && random.NextDouble()<.25) arena?.Motes(r.Points[random.Next(r.Points.Length)],1,.6f,CibariusArenaVisual.Hypha,.1f);
            }
        }
        void Overgrow()
        {
            if(burst) return;
            foreach(var s in sprouts)
            {
                float u=Mathf.Clamp01((t-s.Born)/.4f);s.T.localScale=Vector3.one*s.Size*Mathf.Sin(u*Mathf.PI*.5f)*(1+.25f*Mathf.Sin(u*Mathf.PI));
            }
        }
        void OnDestroy() { rig?.Destroy();rig=null;arena?.Destroy();arena=null;if(threads) Object.Destroy(threads); }
    }
}
