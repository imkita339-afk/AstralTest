using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    public sealed partial class NebulaHeroVisual
    {
        Transform soul,soulCloud,soulStar;
        ParticleSystem rupture;
        Mesh soulMesh;
        Renderer[] soulRenderers;
        bool wasAlive,dead,popped;
        float deathAt;
        public bool SoulVisible => soul && soul.gameObject.activeSelf;
        public int DeathBursts {get;private set;}
        public bool PreviewDead;
        bool TickDeath(float time,float dt)
        {
            bool down=Preview ? PreviewDead : Owner && Owner.IsSpawned && Owner.Health.Value<=0;
            if(!down)
            {
                if(Preview || Owner && Owner.IsSpawned) wasAlive=true;
                if(dead)
                {
                    dead=false;bodyRoot.gameObject.SetActive(true);soul.gameObject.SetActive(false);
                    rupture.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    footIK?.ResetFeet();motionTrail?.Reset(transform.position,-transform.forward,.15f);
                }
                return false;
            }
            if(!dead)
            {
                EnsureSoul();dead=true;popped=false;deathAt=wasAlive ? time : time-1;
                if(movementEffects) movementEffects.Motion(transform.position,Vector3.zero,false,false);
            }
            float age=Mathf.Max(0,time-deathAt);
            if(age<.16f)
            {
                // A short pressure swell precedes the rupture; eyes, hands and feet burst together.
                bodyRoot.localScale=Vector3.one*Appearance.Scale*(1+age*1.8f);
                bodyRoot.localRotation=Quaternion.Euler(0,0,Mathf.Sin(age*95)*age*18);
                return true;
            }
            if(!popped)
            {
                popped=true;bodyRoot.gameObject.SetActive(false);if(gunHolder) gunHolder.gameObject.SetActive(false);if(bowHolder) bowHolder.gameObject.SetActive(false);soul.gameObject.SetActive(true);
                if(wasAlive)
                {
                    DeathBursts++;
                    bool reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
                    int count=reduced ? 16 : 100;
                    for(int i=0;i<count;i++)
                    {
                        float a=i*2.399963f,z=1-2*(i+.5f)/count,r=Mathf.Sqrt(1-z*z);
                        Vector3 direction=new Vector3(Mathf.Cos(a)*r,z,Mathf.Sin(a)*r);
                        var emit=new ParticleSystem.EmitParams{position=transform.position+direction*.35f,velocity=direction*(1.8f+(i%7)*.28f),startSize=.07f+(i%5)*.035f,startColor=i%6==0 ? Appearance.EyeColor : currentRim,startLifetime=.55f+(i%7)*.1f};
                        rupture.Emit(emit,1);
                    }
                }
            }
            float form=Mathf.SmoothStep(0,1,(age-.16f)/.45f);
            soul.localPosition=Vector3.up*(-.18f+Mathf.Sin(time*2)*.055f);
            soul.localScale=Vector3.one*Mathf.Lerp(.08f,.5f,form);
            soulCloud.localRotation=Quaternion.Euler(time*9,time*17,time*6);
            if(!Preview && Camera.main) soulStar.rotation=Quaternion.LookRotation(Camera.main.transform.position-soulStar.position,Camera.main.transform.up);
            soulStar.localScale=Vector3.one*(.39f+Mathf.Sin(time*3)*.025f);
            properties.Clear();properties.SetColor(RimId,currentRim);properties.SetFloat(PhaseId,time*Appearance.CloudSpeed);properties.SetFloat(OpacityId,.9f);
            foreach(var renderer in soulRenderers) renderer.SetPropertyBlock(properties);
            return true;
        }
        void EnsureSoul()
        {
            if(soul) return;
            soul=new GameObject("Remaining stellar soul"){layer=previewLayer}.transform;soul.SetParent(transform,false);
            soulCloud=Sphere("Soul nebula",soul,Vector3.zero,Vector3.one,Appearance.CloudMaterial,null);
            Sphere("Soul outer mist",soulCloud,Vector3.zero,Vector3.one*1.28f,Appearance.CloudMaterial,null);
            soulRenderers=soulCloud.GetComponentsInChildren<Renderer>();
            soulStar=new GameObject("Star inside soul"){layer=previewLayer}.transform;soulStar.SetParent(soul,false);
            var vertices=new Vector3[17];var indices=new int[48];vertices[0]=Vector3.zero;
            for(int i=0;i<16;i++)
            {
                float angle=i*Mathf.PI/8,rad=i%4==0 ? 1 : i%2==0 ? .55f : .22f;
                vertices[i+1]=new Vector3(Mathf.Sin(angle)*rad,Mathf.Cos(angle)*rad,0);
                indices[i*3]=0;indices[i*3+1]=(i+1)%16+1;indices[i*3+2]=i+1;
            }
            soulMesh=new Mesh{name="Soul's eight pointed star"};soulMesh.vertices=vertices;soulMesh.triangles=indices;soulMesh.RecalculateNormals();soulMesh.RecalculateBounds();
            soulStar.gameObject.AddComponent<MeshFilter>().sharedMesh=soulMesh;
            var renderer=soulStar.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=Appearance.EyeMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;
            var go=new GameObject("Nebula rupture"){layer=previewLayer};go.transform.SetParent(transform,false);
            rupture=go.AddComponent<ParticleSystem>();rupture.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=rupture.main;main.loop=false;main.playOnAwake=false;main.maxParticles=120;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=rupture.emission;emission.enabled=false;var shape=rupture.shape;shape.enabled=false;
            var color=rupture.colorOverLifetime;color.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.5f,.3f,.85f),1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.85f,.3f),new GradientAlphaKey(0,1)});color.color=gradient;
            var size=rupture.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,1),new Keyframe(.25f,1.4f),new Keyframe(1,0)));
            var pr=rupture.GetComponent<ParticleSystemRenderer>();pr.sharedMaterial=CosmicVisuals.Particles;pr.shadowCastingMode=ShadowCastingMode.Off;rupture.Play();soul.gameObject.SetActive(false);
        }
        void DisposeDeath() { if(soulMesh) {if(Application.isPlaying) Destroy(soulMesh);else DestroyImmediate(soulMesh);} }
    }
}
