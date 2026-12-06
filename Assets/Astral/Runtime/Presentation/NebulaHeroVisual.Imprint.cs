using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    public sealed partial class NebulaHeroVisual
    {
        Transform imprintRig;
        readonly Transform[] imprintStages=new Transform[(int)ImprintKind.Packleader+1];
        readonly ImprintCord cord=new ImprintCord();
        int imprintShown=-1;
        LineRenderer whipCore, whipBraid, whipWake;
        Mesh lashRibbon;
        MeshRenderer ribbonView;
        ParticleSystem lashMotes;
        Vector3 lastSpark;
        const int RopeSamples=42;
        readonly Vector3[] ropePoints=new Vector3[RopeSamples], braidPoints=new Vector3[RopeSamples], wakePoints=new Vector3[RopeSamples], sweepPoints=new Vector3[RopeSamples];
        readonly Vector3[] ribbonVertices=new Vector3[RopeSamples*2];
        readonly List<SummonView> summonViews=new List<SummonView>(3);

        void PoseImprintShoulders()
        {
            if(Preview || !Owner || !Owner.IsSpawned || !Owner.HasImprint) return;
            var lash=Owner.VisibleLash;
            float invoke=ImprintCastWeight();
            if(invoke>0) bodyRoot.localRotation*=Quaternion.Euler(-5*invoke,-13*invoke,4*invoke);
            if(lash.Side==0) return;
            float t=(float)(Owner.CombatTime-lash.Started)/lash.Duration;
            if(t<0 || t>=1) return;
            float coil=ImprintMotion.Ease(0,.18f,t)-ImprintMotion.Ease(.18f,.39f,t);
            float release=ImprintMotion.Ease(.19f,.43f,t)*(1-ImprintMotion.Ease(.61f,1,t));
            bodyRoot.localRotation*=Quaternion.Euler(6*release-4*coil,(27*coil-34*release)*lash.Side,(6*coil-7*release)*lash.Side);
        }

        float ImprintCastWeight()
        {
            if(Owner.ImprintReadyAt.Value<=0 || !Owner.ImprintSpec) return 0;
            float age=(float)(Owner.CombatTime-Owner.ImprintReadyAt.Value)+Owner.ImprintSpec.SpecialCooldown;
            return ImprintMotion.Ease(0,.12f,age)*(1-ImprintMotion.Ease(.16f,.48f,age));
        }

        void TickImprintPresentation(float time)
        {
            if(!Owner || Preview || !Owner.IsSpawned) return;
            var spec=Owner.ImprintSpec;
            TickSummonViews(spec);
            var kind=Owner.ImprintNode.Value;
            var handle=spec ? spec.Handle(kind) : default;
            if(!Owner.HasImprint || Owner.Health.Value<=0 || !handle.Model)
            {
                if(imprintRig && imprintRig.gameObject.activeSelf) imprintRig.gameObject.SetActive(false);
                cord.Reset();
                return;
            }
            if(!imprintRig)
            {
                imprintRig=new GameObject("Equipped imprint press").transform;
                imprintRig.SetParent(bodyRoot,false);
                whipCore=ImprintEffects.Thread("Energy rope",imprintRig,ImprintEffects.Iris,.14f,RopeSamples);
                whipBraid=ImprintEffects.Thread("Orbiting filament",imprintRig,ImprintEffects.Ice,.045f,RopeSamples);
                whipWake=ImprintEffects.Thread("Whip afterimage",imprintRig,ImprintEffects.Iris,.18f,RopeSamples);
                CreateLashWake();
            }
            if(!imprintRig.gameObject.activeSelf) imprintRig.gameObject.SetActive(true);
            int stage=(int)kind;
            if(imprintShown!=stage)
            {
                if(imprintShown>=0) imprintStages[imprintShown].gameObject.SetActive(false);
                if(!imprintStages[stage])
                {
                    var item=Instantiate(handle.Model,imprintRig,false).transform;
                    item.name=handle.Model.name; imprintStages[stage]=item;
                    foreach(var part in item.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=2;
                    foreach(var renderer in item.GetComponentsInChildren<Renderer>(true))
                    { renderer.sharedMaterial=spec.Finish; renderer.shadowCastingMode=ShadowCastingMode.Off; }
                }
                imprintStages[stage].gameObject.SetActive(true);
                imprintShown=stage;
                cord.Reset();
            }
            imprintRig.localScale=Vector3.one/Mathf.Max(.01f,bodyRoot.lossyScale.x);
            var press=imprintStages[stage];
            var lash=Owner.VisibleLash;
            float t=lash.Side==0 ? 1 : Mathf.Clamp01((float)(Owner.CombatTime-lash.Started)/lash.Duration);
            bool active=t<1;
            var feet=Owner.transform.position;
            if(!active) lash=new ImprintLash{Aim=Owner.transform.forward,Side=1};
            var frame=ImprintMotion.Frame(lash.Aim);
            float weight=active ? ImprintMotion.Ease(0,.13f,t)*(1-ImprintMotion.Ease(.76f,1,t)) : 0;
            Vector3 grip=Vector3.Lerp(hands[1].position,ImprintMotion.Grip(feet,lash.Aim,lash.Side,t),weight);
            float invoke=ImprintCastWeight()*(1-weight);
            if(invoke>0)
            {
                var castFrame=Owner.transform.rotation;
                grip+=castFrame*new Vector3(-.12f,.18f,.18f)*invoke;
                GripHand(0,hands[0].position+castFrame*new Vector3(-.10f,.20f,.30f),castFrame*Vector3.right,castFrame*Vector3.forward,Grip.Open,invoke);
            }
            press.SetPositionAndRotation(grip,ImprintMotion.HandleRotation(lash,t));
            GripHand(1,grip,press.right,press.up,Grip.Handle);
            if(active) hands[0].position+=frame*new Vector3(-.14f,.10f,-lash.Side*.16f)*weight;
            Vector3 socket=press.TransformPoint(handle.Socket);
            float opacity=PlanetVfxStyle.Opacity(Owner);
            bool detail=!PlanetVfxStyle.Reduced;
            whipCore.enabled=opacity>.01f; whipBraid.enabled=detail && whipCore.enabled;
            whipWake.enabled=whipBraid.enabled && t>.29f && t<.69f;
            ribbonView.enabled=whipWake.enabled;
            if(!whipCore.enabled) { cord.Reset(); return; }
            float drive=active && t<=ImprintMotion.ContactEnd ? ImprintMotion.Ease(.035f,ImprintMotion.ContactStart,t) : 0;
            if(drive>0 || whipWake.enabled)
            {
                Vector3 correction=socket-ImprintMotion.Rope(feet,lash,t,0,handle.Socket);
                for(int j=0;j<RopeSamples;j++)
                {
                    float u=j/(RopeSamples-1f);
                    sweepPoints[j]=ImprintMotion.Rope(feet,lash,t,u,handle.Socket)+correction*(1-u);
                    if(whipWake.enabled)
                        wakePoints[j]=ImprintMotion.Rope(feet,lash,Mathf.Max(0,t-.039f),u,handle.Socket)+correction*(1-u);
                }
            }
            cord.Tick(socket,frame*new Vector3(.74f,0,-.67f),Time.deltaTime,sweepPoints,drive);
            for(int j=0;j<RopeSamples;j++)
                ropePoints[j]=drive>=.9999f ? sweepPoints[j] : cord.Sample(j/(RopeSamples-1f));
            if(whipBraid.enabled)
            {
                Vector3 across=frame*Vector3.right;
                for(int j=0;j<RopeSamples;j++)
                {
                    float u=j/(RopeSamples-1f), phase=u*Mathf.PI*(active ? 4.5f : 2.2f)-time*(active ? 6 : 1.6f);
                    Vector3 tangent=(ropePoints[Mathf.Min(j+1,RopeSamples-1)]-ropePoints[Mathf.Max(0,j-1)]).normalized;
                    across=Vector3.ProjectOnPlane(across,tangent);
                    if(across.sqrMagnitude<.0001f) across=Vector3.Cross(tangent,Mathf.Abs(tangent.y)>.8f ? Vector3.forward : Vector3.up);
                    across.Normalize();
                    float radius=(active ? .050f : .024f)*Mathf.Sin(Mathf.PI*u);
                    braidPoints[j]=ropePoints[j]+radius*(across*Mathf.Sin(phase)+Vector3.Cross(across,tangent)*Mathf.Cos(phase));
                }
                whipBraid.SetPositions(braidPoints);
                var c=ImprintEffects.Ice; c.a=opacity*.82f; whipBraid.startColor=whipBraid.endColor=c;
            }
            Color root=ImprintEffects.Iris, tip=Color.Lerp(ImprintEffects.Ice,Color.white,.20f);
            root.a=opacity; tip.a=opacity*(active ? 1 : .72f);
            whipCore.startColor=root; whipCore.endColor=tip; whipCore.widthMultiplier=active ? .195f : .098f;
            whipCore.SetPositions(ropePoints);
            if(whipWake.enabled)
            {
                root.a=0; tip.a=opacity*.19f; whipWake.startColor=root; whipWake.endColor=tip;
                whipWake.SetPositions(wakePoints);
                var matrix=imprintRig.worldToLocalMatrix;
                for(int j=0;j<RopeSamples;j++)
                {
                    ribbonVertices[2*j]=matrix.MultiplyPoint3x4(wakePoints[j]);
                    ribbonVertices[2*j+1]=matrix.MultiplyPoint3x4(ropePoints[j]);
                }
                lashRibbon.vertices=ribbonVertices; lashRibbon.RecalculateBounds();
                var tipPoint=ropePoints[RopeSamples-1]; var motion=tipPoint-lastSpark;
                if(motion.sqrMagnitude>.45f)
                {
                    var seed=new ParticleSystem.EmitParams{position=tipPoint,velocity=-motion.normalized*.80f+Vector3.up*.27f,
                        startLifetime=.17f,startSize=.062f,startColor=new Color(.64f,.9f,1,opacity*.82f)};
                    lashMotes.Emit(seed,1); lastSpark=tipPoint;
                }
            }
            else lastSpark=ropePoints[RopeSamples-1];
        }

        void CreateLashWake()
        {
            var go=new GameObject("Swept silk"){layer=2}; go.transform.SetParent(whipWake.transform,false);
            lashRibbon=new Mesh{name="Energy whip motion trail"}; lashRibbon.MarkDynamic();
            var colors=new Color[RopeSamples*2]; var uv=new Vector2[colors.Length];
            var indices=new int[(RopeSamples-1)*6];
            float opacity=PlanetVfxStyle.Opacity(Owner);
            for(int j=0;j<RopeSamples;j++)
            {
                int k=j*2; float u=j/(RopeSamples-1f);
                var c=Color.Lerp(ImprintEffects.Iris,ImprintEffects.Ice,u); c.a=0; colors[k]=c;
                c.a=.32f*opacity*u*u; colors[k+1]=c; uv[k]=new Vector2(u,0); uv[k+1]=new Vector2(u,.90f);
                if(j==RopeSamples-1) continue;
                int n=j*6;
                indices[n]=k; indices[n+1]=k+1; indices[n+2]=k+2;
                indices[n+3]=k+1; indices[n+4]=k+3; indices[n+5]=k+2;
            }
            lashRibbon.vertices=ribbonVertices; lashRibbon.colors=colors; lashRibbon.uv=uv; lashRibbon.triangles=indices;
            go.AddComponent<MeshFilter>().sharedMesh=lashRibbon;
            ribbonView=go.AddComponent<MeshRenderer>(); ribbonView.sharedMaterial=whipCore.sharedMaterial;
            ribbonView.shadowCastingMode=ShadowCastingMode.Off; ribbonView.receiveShadows=false; ribbonView.enabled=false;
            var sparks=new GameObject("Tip motes"){layer=2}; sparks.transform.SetParent(whipWake.transform,false);
            lashMotes=sparks.AddComponent<ParticleSystem>(); lashMotes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=lashMotes.main; main.maxParticles=24; main.startSpeed=0; main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=lashMotes.emission; emission.rateOverTime=0;
            var size=lashMotes.sizeOverLifetime; size.enabled=true; size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,1,1,0));
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial=CosmicVisuals.Particles; lashMotes.Play();
        }

        void TickSummonViews(ImprintAsset spec)
        {
            var units=Owner.ImprintSummons;
            int count=Owner.HasImprint && Owner.Health.Value>0 && units!=null && spec ? units.Count : 0;
            while(summonViews.Count>count)
            {
                int i=summonViews.Count-1;
                Destroy(summonViews[i].Root.gameObject); summonViews.RemoveAt(i);
            }
            for(int i=0;i<count;i++)
            {
                var unit=units[i];
                if(i==summonViews.Count || summonViews[i].Kind!=unit.Kind)
                {
                    var model=spec.Summon(unit.Kind); if(!model) continue;
                    var view=new SummonView(Owner,unit,model);
                    if(i==summonViews.Count) summonViews.Add(view);
                    else { Destroy(summonViews[i].Root.gameObject); summonViews[i]=view; }
                }
                summonViews[i].Tick(Owner,unit,i);
            }
        }

        internal void DismissSummonViews()
        {
            foreach(var view in summonViews) if(view.Root) Destroy(view.Root.gameObject);
            summonViews.Clear();
        }
        void DisposeImprint()
        {
            DismissSummonViews();
            if(lashRibbon) Destroy(lashRibbon);
            if(imprintRig) Destroy(imprintRig.gameObject);
        }
    }
}
