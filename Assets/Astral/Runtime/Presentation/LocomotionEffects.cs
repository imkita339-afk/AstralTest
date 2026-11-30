using UnityEngine;

namespace Astral
{
    public sealed class LocomotionEffects : MonoBehaviour
    {
        ParticleSystem particles;
        Material effectMaterial;
        Texture2D effectTexture;
        TrailRenderer dashTrail;
        readonly LineRenderer[] pulses=new LineRenderer[3];
        readonly float[] ages=new float[3],strengths=new float[3];
        readonly Vector3[] origins=new Vector3[3],normals=new Vector3[3];
        readonly Color[] colors=new Color[3];
        bool ready;
        Color tint=new Color(.62f,.4f,1);
        Vector3 lastDashPoint;
        float dashDistance;
        bool wasDashing;
        public void Initialize()
        {
            if(ready) return;ready=true;
            // A broad luminous core stays readable from the gameplay camera. The ambient dust
            // texture has a tiny soft center, which made even large movement particles disappear.
            effectTexture=new Texture2D(32,32,TextureFormat.RGBA32,false){name="Movement glow",wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
            {
                float radius=Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))/15.5f;
                float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,1,radius));
                effectTexture.SetPixel(x,y,new Color(1,1,1,alpha));
            }
            effectTexture.Apply();effectMaterial=new Material(CosmicVisuals.Particles){name="Movement glow",mainTexture=effectTexture};
            var go=new GameObject("Movement stardust"){layer=2};go.transform.SetParent(transform,false);
            particles=go.AddComponent<ParticleSystem>();particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=particles.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=480;main.startLifetime=.5f;main.startSize=.15f;main.gravityModifier=.12f;
            var emission=particles.emission;emission.enabled=false;var shape=particles.shape;shape.enabled=false;
            var color=particles.colorOverLifetime;color.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.95f,.55f),new GradientAlphaKey(0,1)});color.color=gradient;
            var size=particles.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,1),new Keyframe(.55f,.85f),new Keyframe(1,0)));
            var renderer=particles.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=effectMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;particles.Play();
            var trailObject=new GameObject("Dash light ribbon"){layer=2};trailObject.transform.SetParent(transform,false);
            dashTrail=trailObject.AddComponent<TrailRenderer>();dashTrail.sharedMaterial=effectMaterial;dashTrail.time=.24f;
            dashTrail.emitting=false;dashTrail.minVertexDistance=.06f;dashTrail.startWidth=.28f;dashTrail.endWidth=0;
            dashTrail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;dashTrail.receiveShadows=false;
            SetTint(tint);
            for(int i=0;i<3;i++)
            {
                var pulse=new GameObject("Movement pulse "+i);pulse.transform.SetParent(transform,false);
                pulses[i]=pulse.AddComponent<LineRenderer>();pulses[i].sharedMaterial=effectMaterial;pulses[i].startWidth=pulses[i].endWidth=.06f;
                pulses[i].enabled=false;ages[i]=1;
            }
        }
        public void SetTint(Color value)
        {
            tint=value;
            if(dashTrail) { Color bright=Color.Lerp(tint,Color.white,.7f);bright.a=.85f;dashTrail.startColor=bright;bright.a=0;dashTrail.endColor=bright; }
        }
        bool Reduced => AstralSession.Instance && AstralSession.Instance.ReducedEffects;
        public void Step(Vector3 point,Vector3 normal) => Step(point,normal,Vector3.zero);
        public void Step(Vector3 point,Vector3 normal,Vector3 velocity)
            => SurfaceStep(point,normal,velocity,GameSound.StepStone);
        internal static GameSound StepSound(RaycastHit hit)
        {
            if (!hit.collider) return GameSound.StepStone;
            if (hit.collider.TryGetComponent<FootstepSurface>(out var finish)) return finish.SoundAt(hit);
            var surface = hit.collider.GetComponentInParent<WorldBiomePropStamp>();
            if(surface)
            {
                switch(surface.Family)
                {
                    case "WasteTank": case "ScrapHeap": case "BrokenDuct": case "Beacon": return GameSound.StepMetal;
                    case "GiantMushroom": case "MushroomCluster": return GameSound.StepSpore;
                }
            }
            return GameSound.StepStone;
        }
        internal void SurfaceStep(Vector3 point,Vector3 normal,Vector3 velocity,GameSound surface)
        {
            if(!ready || Reduced) return;
            float speed=Vector3.ProjectOnPlane(velocity,normal).magnitude;
            bool spores=surface==GameSound.StepSpore,metal=surface==GameSound.StepMetal;
            Color dust=spores ? new Color(.70f,.72f,.39f) : metal ? new Color(.86f,.61f,.37f) : new Color(.68f,.59f,.75f);
            Vector3 kick=normal*(spores ? .95f : .32f)-Vector3.ProjectOnPlane(velocity,normal)*.085f;
            Emit(point+normal*.04f,kick,(metal ? 3 : 7)+Mathf.RoundToInt(Mathf.Min(speed,10)*.35f),
                metal ? .055f : .099f,spores ? .64f : metal ? .19f : .32f,dust,
                Quaternion.FromToRotation(Vector3.up,normal),spores ? .45f : metal ? 1.45f : 1);
            // The step leaves a soft print of the hero's light, a ripple and a few rising motes.
            float weight=Mathf.Lerp(.7f,1.25f,Mathf.InverseLerp(2,9,speed));
            WeaponSwingVfx.Footfall(point,normal,tint,dust,weight);
            if(metal)
            {
                // Metal throws a couple of quick sparks instead of soft dust.
                for(int i=0;i<2;i++)
                    Emit(point+normal*.05f,normal*1.6f+Random.insideUnitSphere*1.2f,1,.04f,.16f,new Color(1,.78f,.45f),null,.3f);
            }
        }
        public void Jump(Vector3 point,int count)
        {
            if(!ready) return;
            if(!Reduced) Emit(point+Vector3.up*.1f,Vector3.down*.3f,count==1 ? 16 : 22,.12f,.45f);
            Pulse(point,Vector3.up,count==1 ? .45f : .62f);
        }
        public void Dash(Vector3 position,Vector3 direction)
        {
            if(!ready || Reduced) return;
            direction=direction.normalized;
            Emit(position,-direction*2.5f,34,.24f,.48f);
            Pulse(position,direction,1.05f);
        }
        public void Motion(Vector3 position,Vector3 direction,bool dashing,bool grounded)
        {
            if(!ready) return;
            if(!dashing || Reduced) { if(Reduced) dashTrail.Clear();wasDashing=false;dashDistance=0;lastDashPoint=position;return; }
            if(!wasDashing) { dashTrail.Clear();dashTrail.AddPosition(position);lastDashPoint=position;dashDistance=0;wasDashing=true;return; }
            Vector3 segment=position-lastDashPoint;float distance=segment.magnitude;
            if(distance>5) { dashTrail.Clear();lastDashPoint=position;dashDistance=0;return; }
            dashTrail.AddPosition(position);
            const float spacing=.12f;
            if(distance>.0001f)
            {
                for(float offset=spacing-dashDistance;offset<=distance;offset+=spacing)
                {
                    Vector3 point=lastDashPoint+segment*(offset/distance);
                    Emit(point,-direction*1.4f,4,.2f,.42f);
                    if(grounded) Emit(point-Vector3.up*.68f,Vector3.up*.65f-direction*.8f,2,.16f,.45f);
                }
                dashDistance=(dashDistance+distance)%spacing;
            }
            lastDashPoint=position;
        }
        public void Land(Vector3 point,Vector3 normal,float speed)
        {
            if(!ready) return;
            float power=Mathf.Clamp01((speed-3)/15);
            if(!Reduced) Emit(point+normal*.08f,normal*(.7f+power),16+Mathf.RoundToInt(power*16),.1f+power*.06f,.45f);
            Pulse(point,normal,.55f+power*.55f);
            WeaponSwingVfx.Footfall(point,normal,tint,new Color(.68f,.59f,.75f),1.5f+power*1.5f);
        }
        void Emit(Vector3 position,Vector3 velocity,int count,float size,float life,Color? color=null,
            Quaternion? surfaceRotation=null,float spread=1)
        {
            if(!particles.isPlaying) particles.Play();
            for(int i=0;i<count;i++)
            {
                float a=Random.value*Mathf.PI*2;
                Vector3 scatter=new Vector3(Mathf.Cos(a)*spread,Random.value*.4f,Mathf.Sin(a)*spread)*(.4f+Random.value*.85f);
                if(surfaceRotation.HasValue) scatter=surfaceRotation.Value*scatter;
                var emit=new ParticleSystem.EmitParams{position=position,velocity=velocity+scatter,startSize=size*(.65f+Random.value*.7f),startLifetime=life*(.8f+Random.value*.4f),startColor=color ?? Color.Lerp(tint,Color.white,.65f)};
                particles.Emit(emit,1);
            }
        }
        void Pulse(Vector3 point,Vector3 normal,float strength)
        {
            if(Reduced) return;
            int index=0;for(int i=1;i<3;i++) if(ages[i]>ages[index]) index=i;
            origins[index]=point+normal*.025f;normals[index]=normal;strengths[index]=strength;colors[index]=tint;ages[index]=0;
        }
        void LateUpdate()
        {
            if(!ready) return;
            for(int i=0;i<3;i++)
            {
                ages[i]+=Time.deltaTime;pulses[i].enabled=ages[i]<.34f;if(!pulses[i].enabled) continue;
                float t=ages[i]/.34f,radius=Mathf.Lerp(.12f,strengths[i],1-(1-t)*(1-t));
                Color color=Color.Lerp(colors[i],Color.white,.6f);color.a=(1-t)*.95f;pulses[i].startColor=pulses[i].endColor=color;
                Vector3 u=Vector3.Cross(normals[i],Vector3.forward).normalized;if(u.sqrMagnitude<.1f) u=Vector3.right;
                Vector3 v=Vector3.Cross(normals[i],u);pulses[i].positionCount=33;
                for(int p=0;p<33;p++) { float a=p/32f*Mathf.PI*2;pulses[i].SetPosition(p,origins[i]+(u*Mathf.Cos(a)+v*Mathf.Sin(a))*radius); }
            }
        }
        void OnDestroy()
        {
            if(effectMaterial) { if(Application.isPlaying) Destroy(effectMaterial);else DestroyImmediate(effectMaterial); }
            if(effectTexture) { if(Application.isPlaying) Destroy(effectTexture);else DestroyImmediate(effectTexture); }
        }
    }
}
