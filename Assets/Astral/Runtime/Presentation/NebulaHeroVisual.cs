using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // All geometry is cosmetic. The gameplay capsule and network movement stay on the player root.
    public sealed partial class NebulaHeroVisual : MonoBehaviour
    {
        public HeroAppearanceAsset Appearance;
        public AstralPlayer Owner;
        public bool Preview;
        public float PreviewSpeed;
        public bool PreviewAirborne,PreviewAction;
        public HeroBuildAccent PreviewAccent = new HeroBuildAccent(AttributeKind.Lux, false);
        readonly List<Renderer> bodies=new List<Renderer>(),clouds=new List<Renderer>();
        readonly Transform[] hands=new Transform[2],feet=new Transform[2],eyes=new Transform[2],wisps=new Transform[4];
        readonly Renderer[] eyeRenderers=new Renderer[2];
        Renderer coreSkin,mantle,outerMist;
        AstralHUD inventoryHud;
        MeshRenderer planetOrbit;
        MaterialPropertyBlock properties;
        readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[320];
        Transform body,bodyRoot;
        internal Transform LivingCore => SoulVisible ? soul : body ? body : transform;
        ParticleSystem dust;
        WorldSpaceMotionTrail motionTrail;
        ProceduralFootIK footIK;
        LocomotionEffects movementEffects;
        CharacterMotor motor;
        Vector3 measuredVelocity;
        ActionPulse landingCompression,stepCompression,launchLean,weaponLean;
        Vector3 launchDirection,weaponDirection;
        bool moving;
        float jumpStretch;
        HeroMotionState characterMotion;
        bool remoteGrounded,remoteDashing;
        float remoteDashUntil;
        Mesh orbitMesh,bodyMesh,footMesh;
        Color currentNebula,currentRim;
        Vector3 previousPosition;
        float speed;
        bool initialized;
        int previewLayer;
        static readonly int CoreId=Shader.PropertyToID("_CoreColor"),CloudId=Shader.PropertyToID("_NebulaColor"),RimId=Shader.PropertyToID("_RimColor"),PhaseId=Shader.PropertyToID("_Phase"),OpacityId=Shader.PropertyToID("_Opacity"),ColorId=Shader.PropertyToID("_Color");
        static readonly int OpeningId=Shader.PropertyToID("_InventoryOpening");

        public void Initialize(HeroAppearanceAsset appearance)
        {
            if(initialized) return;
            Appearance=appearance;
            if(!Appearance || !Appearance.BodyMaterial || !Appearance.CloudMaterial || !Appearance.OrbitMaterial || !Appearance.EyeMaterial)
            { Debug.LogError("Astral: hero appearance materials are missing. Run Astral Setup.",this); enabled=false;return; }
            characterMotion=new HeroMotionState(GetInstanceID());properties=new MaterialPropertyBlock();initialized=true;previousPosition=transform.position;previewLayer=gameObject.layer;
            bodyMesh=CreateBodyMesh();currentNebula=Appearance.NebulaColor;currentRim=Appearance.RimColor;
            bodyRoot=new GameObject("Nebula silhouette").transform;bodyRoot.SetParent(transform,false);
            // The nebula is the head now: the old body ellipsoid with its eyes, scaled down onto the robe's collar.
            head=BuildHead();
            body=Sphere("Living core",head,new Vector3(0,.03f,0),new Vector3(1.35f,1.23f,1.21f),Appearance.BodyMaterial,bodies,bodyMesh);
            coreSkin=body.GetComponent<Renderer>();
            mantle=Sphere("Cloud mantle",body,Vector3.zero,Vector3.one*1.055f,Appearance.CloudMaterial,clouds,bodyMesh).GetComponent<Renderer>();
            outerMist=Sphere("Outer mist",body,Vector3.zero,Vector3.one*1.13f,Appearance.CloudMaterial,clouds,bodyMesh).GetComponent<Renderer>();
            for(int i=0;i<2;i++)
            {
                float side=i==0 ? -1 : 1;
                // Empty anchors: the gloves and boots of the outfit hang under them.
                hands[i]=new GameObject("Floating hand "+i){layer=previewLayer}.transform;hands[i].SetParent(bodyRoot,false);
                hands[i].localPosition=new Vector3(side*HandSpread,HandHeight,.02f);
                feet[i]=new GameObject("Floating foot "+i){layer=previewLayer}.transform;feet[i].SetParent(bodyRoot,false);
                feet[i].localPosition=new Vector3(side*FootSpread,-.72f,.1f);
                eyes[i]=Sphere("White eye "+i,head,new Vector3(side*.19f,.10f,.579f),new Vector3(.145f,.32f,.065f),Appearance.EyeMaterial,null);
                eyes[i].localRotation=Quaternion.Euler(-5,side*10,side*-8);
                eyeRenderers[i]=eyes[i].GetComponent<Renderer>();
            }
            BuildOutfit();
            for(int i=0;i<wisps.Length;i++)
                wisps[i]=Sphere("Nebula stream "+i,bodyRoot,new Vector3(0,.1f,-.4f-i*.22f),Vector3.one,Appearance.CloudMaterial,clouds);
            motionTrail=new WorldSpaceMotionTrail();
            if(Owner)
            {
                inventoryHud=AstralSession.Instance.GetComponent<AstralHUD>();
                var catalog=AstralSession.Instance.Catalog;
                AttachLocomotion(Owner.transform,catalog.FootIK);
                motor=Owner.Motor;
                if(motor) { motor.Jumped+=OnJump;motor.Landed+=OnLand;motor.Dashed+=OnDash; }
            }
            orbitMesh=CreateOrbitMesh();
            var orbitObject=new GameObject("Active planet orbit"){layer=previewLayer};orbitObject.transform.SetParent(bodyRoot,false);
            orbitObject.AddComponent<MeshFilter>().sharedMesh=orbitMesh;
            planetOrbit=orbitObject.AddComponent<MeshRenderer>();planetOrbit.sharedMaterial=Appearance.OrbitMaterial;
            planetOrbit.shadowCastingMode=ShadowCastingMode.Off;planetOrbit.receiveShadows=false;
            var dustObject=new GameObject("Stellar dust"){layer=previewLayer};dustObject.transform.SetParent(head,false);
            dust=dustObject.AddComponent<ParticleSystem>();dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=dust.main;main.loop=false;main.playOnAwake=false;main.startSpeed=0;main.maxParticles=320;main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            var emission=dust.emission;emission.enabled=false;var shape=dust.shape;shape.enabled=false;
            var renderer=dust.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CosmicVisuals.Particles;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            dust.Play();
            Tick(1.5f,0);
        }
        Transform Sphere(string name,Transform parent,Vector3 position,Vector3 scale,Material material,List<Renderer> group,Mesh shape=null)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name=name;go.layer=previewLayer;
            go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            var collider=go.GetComponent<Collider>();collider.enabled=false;
            if(Application.isPlaying) Destroy(collider);else DestroyImmediate(collider);
            var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            if(shape) go.GetComponent<MeshFilter>().sharedMesh=shape;
            group?.Add(renderer);return go.transform;
        }
        void LateUpdate()
        {
            if(!initialized) return;
            float dt=Mathf.Max(.001f,Time.deltaTime);
            measuredVelocity=(transform.position-previousPosition)/dt;
            if(measuredVelocity.magnitude>45) { measuredVelocity=Vector3.zero;footIK?.ResetFeet(); }
            if(Owner && Owner.IsOwner && motor) measuredVelocity=motor.Velocity;
            float currentSpeed=new Vector2(measuredVelocity.x,measuredVelocity.z).magnitude;
            previousPosition=transform.position;speed=Mathf.Lerp(speed,Mathf.Min(15,currentSpeed),1-Mathf.Exp(-8*dt));
            Tick(Time.time,dt);
        }
        public void Tick(float time,float deltaTime=0)
        {
            if(!initialized) return;
            if(TickDeath(time,deltaTime))
            {
                if(imprintRig || summonViews.Count>0) TickImprintPresentation(time);
                return;
            }
            var accent=Owner && !Preview ? HeroBuildAccent.From(Owner.Build) : PreviewAccent;
            if(Preview) { speed=PreviewSpeed;measuredVelocity=PreviewVelocity; }
            bool localMotor=!Preview && Owner && Owner.IsOwner && motor;
            bool dashing=Preview ? PreviewAction && speed>12 : localMotor ? motor.Dashing : Time.time<remoteDashUntil;
            bool onGround=Preview ? !PreviewAirborne : localMotor ? motor.Grounded
                : !footIK || !Owner || !Owner.IsSpawned || footIK.RootSupported(measuredVelocity);
            bool feetFree=!onGround || dashing;
            bool action=Preview ? PreviewAction : Owner && Time.time-Owner.LastActionTime<.65f;
            if(Preview && !footIK) jumpStretch=PreviewAirborne ? .6f : 0;
            characterMotion.Tick(time,deltaTime,speed,feetFree || action);
            float run=Mathf.Clamp01(speed/10);
            float gait=footIK ? footIK.GaitPhase : time*(3+speed*.7f);
            float walk=feetFree ? 0 : Mathf.Clamp01(speed/3);
            bodyRoot.localScale=Vector3.one*Appearance.Scale;
            float landingSquash=landingCompression.Value;
            float stepSquash=feetFree ? 0 : stepCompression.Value;
            jumpStretch=Mathf.MoveTowards(jumpStretch,0,deltaTime*4);
            var pose=ReadPose(time,deltaTime,run,walk,gait,feetFree,dashing,landingSquash,stepSquash);
            PoseBody(ref pose);
            PoseImprintShoulders();
            float climb=pose.Rise*pose.Air*.07f;
            body.localScale=new Vector3((1.36f+Mathf.Sin(time*1.8f)*.015f)*(1+landingSquash*.12f-jumpStretch*.04f-climb*.4f),(1.17f-run*.05f)*(1-landingSquash*.2f+jumpStretch*.11f+climb),(1.20f+run*.12f)*(1+landingSquash*.12f));
            body.localScale=Vector3.Scale(body.localScale,new Vector3(1+.025f*stepSquash,1-.055f*stepSquash,1+.025f*stepSquash));
            if(Owner && !Preview || footIK) ApplyActionPose(feetFree,landingSquash);
            float hurt=Owner && !Preview ? Owner.IncomingDamage.Impact(Time.unscaledTime) : 0;
            float flinch=0;
            if(hurt>0 && !ReducedEffects)
            {
                flinch=hurt;
                Vector3 from=transform.InverseTransformDirection(Owner.IncomingDamage.TowardSource);
                bodyRoot.localPosition-=(from*.13f+Vector3.up*.07f)*flinch;
                bodyRoot.localRotation*=Quaternion.Euler(-from.z*12*flinch,0,from.x*12*flinch);
                body.localScale=Vector3.Scale(body.localScale,new Vector3(1+.10f*flinch,1-.20f*flinch,1+.07f*flinch));
            }
            Color tint=Appearance.TintFor(accent.Dominant);
            Color nebula=Color.Lerp(Appearance.NebulaColor,tint,Appearance.BuildTintInfluence);
            Color rim=Color.Lerp(Appearance.RimColor,tint,Appearance.BuildTintInfluence*.75f);
            float colorBlend=deltaTime>0 ? 1-Mathf.Exp(-5*deltaTime) : 1;
            currentNebula=Color.Lerp(currentNebula,nebula,colorBlend);currentRim=Color.Lerp(currentRim,rim,colorBlend);
            nebula=currentNebula;rim=currentRim;
            nebula=Color.Lerp(nebula,new Color(.98f,.19f,.13f),hurt);
            rim=Color.Lerp(rim,new Color(1,.62f,.37f),hurt);
            float phase=time*Appearance.CloudSpeed;
            float opening=!Preview && Owner && Owner.IsOwner && inventoryHud ? inventoryHud.MatterOpening : 0;
            properties.Clear();properties.SetColor(CoreId,Appearance.CoreColor);properties.SetColor(CloudId,nebula);properties.SetColor(RimId,rim);properties.SetFloat(PhaseId,phase);
            foreach(var renderer in bodies) renderer.SetPropertyBlock(properties);
            if(opening>0)
            {
                properties.SetFloat(OpeningId,opening);
                coreSkin.SetPropertyBlock(properties);
            }
            properties.Clear();properties.SetColor(RimId,rim);properties.SetFloat(PhaseId,phase);properties.SetFloat(OpacityId,.76f);
            foreach(var renderer in clouds) renderer.SetPropertyBlock(properties);
            if(opening>0)
            {
                properties.SetFloat(OpeningId,opening);
                mantle.SetPropertyBlock(properties);
                outerMist.SetPropertyBlock(properties);
            }
            float eyeRetreat=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.68f,opening));
            float blink=characterMotion.Blink*(1-eyeRetreat);
            for(int i=0;i<2;i++)
            {
                float side=i==0 ? -1 : 1;
                float curiosity=side*characterMotion.Gaze;
                float eyeHeight=(.365f-side*.013f+.025f*curiosity)*(1-.21f*run+.10f*jumpStretch);
                eyes[i].localScale=new Vector3(.153f+.012f*run,eyeHeight*Mathf.Lerp(.055f,1,blink),.072f);
                // Evaluate the ellipsoid after squash/stretch. Include the shader's maximum
                // vertex displacement so the opaque body can never swallow the eyes.
                float ex=side*(.194f-characterMotion.Hands*.018f)+characterMotion.Gaze*.043f;
                float ey=.122f-side*.015f+.016f*curiosity-characterMotion.Hands*.047f+run*.017f;
                Vector3 scale=body.localScale;
                float a=scale.x*.5f,b=scale.y*.5f,c=scale.z*.5f;
                float ez=c*Mathf.Sqrt(Mathf.Max(.05f,1-ex*ex/(a*a)-(ey-body.localPosition.y)*(ey-body.localPosition.y)/(b*b)));
                eyes[i].localPosition=new Vector3(ex,ey,ez+.055f-eyeRetreat*.15f);
                eyes[i].localRotation=Quaternion.Euler(-7+characterMotion.Hands*7,side*13,-10+side*3+side*run*12+characterMotion.Gaze*7);
                properties.Clear();properties.SetColor(ColorId,Appearance.EyeColor);eyeRenderers[i].SetPropertyBlock(properties);
                float swing=side*Mathf.Cos(gait-.30f)*walk;
                if(!footIK)
                    feet[i].localPosition=feetFree ? new Vector3(side*FootSpread,-.62f,-.08f) : new Vector3(side*(FootSpread+walk*.02f),-.72f+Mathf.Max(0,side*Mathf.Sin(gait))*walk*.12f,.10f-swing*.20f);
            }
            PoseHead(ref pose);
            PoseHands(ref pose,flinch);
            PoseRobe(ref pose,flinch);
            handGrip[0]=handGrip[1]=Grip.Free;
            TickHammerPresentation(time);
            TickSwordPresentation();
            TickFirearmPresentation();
            TickBowPresentation();
            TickImprintPresentation(time);
            PoseFingers(ref pose);
            float spacing=Appearance.TrailSpacing*(1+Mathf.Clamp01(speed/12)*Appearance.TrailStretch);
            motionTrail.Tick(bodyRoot.position,transform.forward,measuredVelocity,spacing,Appearance.TrailSoftness,deltaTime);
            for(int i=0;i<wisps.Length;i++)
            {
                bool active=run>.06f;wisps[i].gameObject.SetActive(active);
                if(!active) continue;
                int index=3+i*3;Vector3 point=motionTrail[index];Vector3 tangent=motionTrail[index-2]-motionTrail[index];
                float taper=1-i*.19f;
                wisps[i].position=Vector3.Lerp(head.position,point,run)+Vector3.up*((1-taper)*.2f+Mathf.Sin(time*2-i*.6f)*.055f);
                if(tangent.sqrMagnitude>.001f) wisps[i].rotation=Quaternion.LookRotation(tangent,Vector3.up);
                // The streams leave the head, so they are cut to its size.
                wisps[i].localScale=new Vector3(.58f*run*taper,.31f*run*taper,(.48f+spacing*3)*run)*.62f;
            }
            planetOrbit.enabled=accent.PlanetActive;
            if(accent.PlanetActive)
            {
                planetOrbit.transform.localScale=Vector3.one*Appearance.OrbitSize;
                planetOrbit.transform.localRotation=Quaternion.Euler(18,Mathf.Sin(time*.17f)*14,-18+Mathf.Sin(time*.2f)*4);
                properties.Clear();properties.SetColor(RimId,Color.Lerp(rim,Appearance.EyeColor,.13f));properties.SetFloat(PhaseId,phase);properties.SetFloat(OpacityId,.69f);planetOrbit.SetPropertyBlock(properties);
            }
            UpdateDust(time,rim,opening);
            if(footIK && deltaTime>0)
            {
                movementEffects.SetTint(Color.Lerp(rim,Appearance.EyeColor,.2f));
                for(int i=0;i<footIK.Feet.Length;i++) { var home=footIK.Feet[i].Home;home.x=(i==0 ? -1 : 1)*(FootSpread+walk*.02f);footIK.Feet[i].Home=home; }
                footIK.Tick(deltaTime,measuredVelocity,!feetFree);
                movementEffects.Motion(bodyRoot.position,DashDirection(),dashing,onGround);
                if(Owner && !Owner.IsOwner)
                {
                    if(onGround && !remoteGrounded && measuredVelocity.y<0) OnLand(-measuredVelocity.y);
                    if(!onGround && remoteGrounded && measuredVelocity.y>2) OnJump(1);
                    if(dashing && !remoteDashing) OnDash();
                    remoteGrounded=onGround;remoteDashing=dashing;
                }
            }
        }
        void OnFootPlant(Vector3 point,Vector3 normal)
        {
            if(!movementEffects || !Preview && (!Owner || !Owner.IsSpawned || Owner.Health.Value<=0)) return;
            var sound=LocomotionEffects.StepSound(footIK.PlantedHit);
            float weight=Mathf.Lerp(.48f,1,Mathf.InverseLerp(0,9,Vector3.ProjectOnPlane(measuredVelocity,normal).magnitude));
            stepCompression.Play(ReducedEffects ? weight*.35f : weight,.115f);
            movementEffects.SurfaceStep(point,normal,measuredVelocity,sound);
            if(Owner) GameplayAudio.Play(sound,Owner.NetworkObjectId,point,Owner.IsOwner,weight);
        }
        Transform Ground => Owner ? Owner.transform : footIK ? footIK.Root : transform;
        static bool ReducedEffects => AstralSession.Instance && AstralSession.Instance.ReducedEffects;
        public Vector3 PreviewVelocity;
        void AttachLocomotion(Transform ground,FootIKProfile profile)
        {
            footIK=gameObject.AddComponent<ProceduralFootIK>();footIK.AutomaticUpdate=false;
            footIK.Initialize(ground,profile,new[]{new FootRig{Foot=feet[0],Home=new Vector3(-FootSpread,.18f,.1f),StepGroup=0},new FootRig{Foot=feet[1],Home=new Vector3(FootSpread,.18f,.1f),StepGroup=1}});
            movementEffects=ground.gameObject.AddComponent<LocomotionEffects>();movementEffects.Initialize();footIK.FootPlanted+=OnFootPlant;
        }
#if UNITY_EDITOR
        public static double? OfflineClock { set => ActionPulse.OfflineClock=value; }
        public void AttachPreviewLocomotion(Transform ground,FootIKProfile profile)
        {
            if(Preview && !footIK) AttachLocomotion(ground,profile);
        }
        public void PreviewJump() => OnJump(1);
        public void PreviewLand(float impact) => OnLand(impact);
        public void PreviewDash() => OnDash();
#endif
        Vector3 DashDirection() => motor && Owner && Owner.IsOwner ? motor.DashDirection : measuredVelocity.sqrMagnitude>1 ? measuredVelocity.normalized : transform.forward;
        void OnJump(int count) { jumpStretch=1;if(movementEffects) movementEffects.Jump(Ground.position,count); }
        void OnLand(float speed) { landingCompression.Play(Mathf.InverseLerp(2.5f,13,speed),.24f);if(movementEffects) movementEffects.Land(Ground.position,motor ? motor.GroundNormal : Vector3.up,speed); }
        internal void ObserveDash(float duration) => remoteDashUntil=Time.time+duration;
        void OnDash()
        {
            launchDirection=DashDirection();
            launchLean.Play(15,.19f);
            if(movementEffects) movementEffects.Dash(bodyRoot.position,DashDirection());
        }
        internal void WeaponGesture(Vector3 direction,float degrees,float seconds)
        {
            direction.y=0;
            weaponDirection=direction.sqrMagnitude>.001f ? direction.normalized : transform.forward;
            weaponLean.Play(degrees,seconds);
        }
        void ApplyActionPose(bool feetFree,float landing)
        {
            Vector3 travel=Vector3.ProjectOnPlane(measuredVelocity,Vector3.up);
            float speedSquared=travel.sqrMagnitude;
            if(speedSquared<.12f) moving=false;
            else if(!moving && speedSquared>.60f)
            {
                moving=true;
                if(!feetFree)
                {
                    launchDirection=travel.normalized;
                    launchLean.Play(8,.15f);
                }
            }
            if(Owner && Owner.HammerBusy) return;
            float amount=ReducedEffects ? .35f : 1;
            Vector3 lean=transform.InverseTransformDirection(launchDirection*launchLean.Value+weaponDirection*weaponLean.Value)*amount;
            bodyRoot.localPosition+=lean*.008f-Vector3.up*(landing*.12f*amount);
            bodyRoot.localRotation*=Quaternion.Euler(lean.z,0,-lean.x);
        }
        void UpdateDust(float time,Color color,float opening)
        {
            bool reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            int count=Mathf.Clamp(Appearance.DustBudget,0,particles.Length);
            if(reduced) count=Mathf.Min(count,40);
            var camera=Preview ? null : Camera.main;
            if(camera && Vector3.Distance(camera.transform.position,transform.position)>28) count=Mathf.Min(count,50);
            Vector3 across=opening>0 && camera
                ? head.InverseTransformDirection(camera.transform.up*.92f-camera.transform.right*.392f) : Vector3.zero;
            for(int i=0;i<count;i++)
            {
                float y=1-2*((i+.5f)/count),r=Mathf.Sqrt(1-y*y),a=i*2.399963f+time*.06f;
                float drift=Mathf.Sin(time*.6f+i*7.1f)*.043f;
                float bank=Mathf.Clamp01(y*.72f-Mathf.Cos(a)*r*.64f);
                float lift=bank*bank*(.5f+.5f*Mathf.Sin(i*17.3f+time*.44f));
                particles[i].position=new Vector3(Mathf.Cos(a)*r*(.705f+drift)-.082f*lift,y*(.606f+drift)+.067f*lift,Mathf.Sin(a)*r*(.628f+drift));
                particles[i].position+=new Vector3(Mathf.Sin(time+i)*.012f,Mathf.Cos(time*.7f+i)*.01f,0);
                if(opening>0)
                {
                    float side=Vector3.Dot(particles[i].position,across);
                    float displacement=.43f*opening*(1-Mathf.SmoothStep(0,1,Mathf.Abs(side)/.68f));
                    particles[i].position+=across*(Mathf.Sign(side)*displacement);
                }
                // Sizes are in head space (Hierarchy scaling), a bit larger than on the old body to stay visible.
                particles[i].startSize=i%13==0 ? .034f : .019f;
                Color tint=i%13==0 ? Appearance.EyeColor : color;tint.a=(i%13==0 ? .72f : .31f)*(.46f+.54f*bank);
                particles[i].startColor=tint;particles[i].remainingLifetime=1000;particles[i].startLifetime=1000;
            }
            dust.SetParticles(particles,count);
        }
        static Mesh CreateOrbitMesh()
        {
            const int segments=160;var vertices=new Vector3[(segments+1)*2];var uv=new Vector2[vertices.Length];var indices=new int[segments*6];
            for(int i=0;i<=segments;i++)
            {
                float t=i/(float)segments,a=t*Mathf.PI*2;
                float width=.11f+.035f*Mathf.Sin(a*3);
                for(int edge=0;edge<2;edge++)
                {
                    float r=.94f+(edge==0 ? -width : width);
                    vertices[i*2+edge]=new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a*2)*.02f,Mathf.Sin(a)*r);
                    uv[i*2+edge]=new Vector2(t,edge);
                }
                if(i==segments) continue;
                int p=i*6,v=i*2;indices[p]=v;indices[p+1]=v+2;indices[p+2]=v+1;indices[p+3]=v+1;indices[p+4]=v+2;indices[p+5]=v+3;
            }
            var mesh=new Mesh{name="Nebula orbit ribbon"};mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;mesh.RecalculateBounds();return mesh;
        }
        static Mesh CreateBodyMesh(bool foot=false)
        {
            int segments=foot ? 32 : 80,rows=foot ? 20 : 48;
            Vector3 Surface(Vector3 p)
            {
                if(foot)
                {
                    // A low pad with a tuft at the heel, formed from one closed surface.
                    float toe=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.55f,.63f,p.z));
                    float heel=Mathf.Exp(-14*(p.z+.48f)*(p.z+.48f));
                    float cleft=Mathf.Exp(-31*(p.z+.11f)*(p.z+.11f));
                    p.y=p.y*(.71f+.25f*toe)+Mathf.Clamp01(p.y+.12f)*(.40f*heel-.16f*cleft);
                    p.x*=.77f+.23f*toe;
                }
                else
                {
                    // Broader shoulders and a softer lower contour within the original envelope.
                    p.x*=1+.32f*p.y*Mathf.Abs(p.y);
                    p.y+=.075f*p.x*(1-p.y*p.y);
                }
                return p*.5f;
            }
            var vertices=new Vector3[(segments+1)*(rows+1)];var normals=new Vector3[vertices.Length];var uv=new Vector2[vertices.Length];var indices=new int[segments*rows*6];
            for(int y=0;y<=rows;y++) for(int x=0;x<=segments;x++)
            {
                float u=x/(float)segments,v=y/(float)rows,a=u*Mathf.PI*2,b=v*Mathf.PI;
                int index=y*(segments+1)+x;
                var n=new Vector3(Mathf.Sin(b)*Mathf.Cos(a),Mathf.Cos(b),Mathf.Sin(b)*Mathf.Sin(a));
                var tangent=new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a));
                var bitangent=Vector3.Cross(n,tangent);
                vertices[index]=Surface(n);uv[index]=new Vector2(u,v);
                var du=Surface((n+.003f*tangent).normalized)-Surface((n-.003f*tangent).normalized);
                var dv=Surface((n+.003f*bitangent).normalized)-Surface((n-.003f*bitangent).normalized);
                normals[index]=Vector3.Cross(du*1000,dv*1000).normalized;
                if(y==rows || x==segments) continue;
                int p=(y*segments+x)*6,next=index+segments+1;
                indices[p]=index;indices[p+1]=index+1;indices[p+2]=next;indices[p+3]=index+1;indices[p+4]=next+1;indices[p+5]=next;
            }
            var mesh=new Mesh{name=foot ? "Floating dust pad" : "Nebula mantle"};mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.triangles=indices;mesh.RecalculateBounds();return mesh;
        }
        void OnDestroy()
        {
            DisposeDeath();
            DisposeImprint();
            DisposeBow();
            if(motor) { motor.Jumped-=OnJump;motor.Landed-=OnLand;motor.Dashed-=OnDash; }
            if(footIK) footIK.FootPlanted-=OnFootPlant;
            if(orbitMesh) { if(Application.isPlaying) Destroy(orbitMesh);else DestroyImmediate(orbitMesh); }
            if(bodyMesh) { if(Application.isPlaying) Destroy(bodyMesh);else DestroyImmediate(bodyMesh); }
            if(footMesh) { if(Application.isPlaying) Destroy(footMesh);else DestroyImmediate(footMesh); }
        }
    }
}
