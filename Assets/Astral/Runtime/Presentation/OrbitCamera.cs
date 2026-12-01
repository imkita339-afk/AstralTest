using UnityEngine;

namespace Astral
{
    [DefaultExecutionOrder(10)]
    public sealed class OrbitCamera : MonoBehaviour
    {
        public Transform Target;
        public float Sensitivity=2.2f;
        float yaw, pitch=22;
        AstralPlayer player;
        Transform previousTarget;
        NebulaHeroVisual hero;
        AstralHUD hud;
        Camera cameraComponent;
        Vector3 lookAhead,orbitPosition;
        bool pointerWasFree=true;
        ActionPulse landingPulse,contactPulse;
        // Directional screen shake: a damped spring kick along the blow plus a little cross noise.
        double shakeBegan;float shakeAmplitude,shakeDuration;Vector3 shakeAxis;
        internal void Shake(float amplitude,float duration,Vector3 direction,float startsIn=0)
        {
            double begins=Time.timeAsDouble+startsIn;
            // A stronger kick replaces a weaker one; a weaker one never truncates a stronger.
            if(ShakeOffset().magnitude>amplitude*.8f && Time.timeAsDouble<shakeBegan+shakeDuration) return;
            shakeBegan=begins;shakeAmplitude=amplitude;shakeDuration=Mathf.Max(.05f,duration);
            Vector3 flat=Vector3.ProjectOnPlane(direction,Vector3.up);
            shakeAxis=flat.sqrMagnitude>.001f ? flat.normalized : Random.onUnitSphere;
        }
        Vector3 ShakeOffset()
        {
            float t=(float)(Time.timeAsDouble-shakeBegan)/Mathf.Max(.001f,shakeDuration);
            if(t<0 || t>=1 || shakeAmplitude<=0) return Vector3.zero;
            float envelope=(1-t)*(1-t);
            float spring=Mathf.Sin(t*Mathf.PI*5.5f);
            float noise=(Mathf.PerlinNoise((float)shakeBegan*7.3f,t*18)-.5f)*2;
            return (shakeAxis*spring+Vector3.up*noise*.6f)*shakeAmplitude*envelope;
        }
        float baseFov=65,movementFov,aimFov,aimBlend,recoil;
        // Degrees the owner's gun scope takes off the field of view; set every frame by the player.
        // Any scope also brings the camera in over the right shoulder and slows the mouse to match the zoom.
        internal float AimFov;
        // Gun recoil: the view climbs a little and settles back on its own; the player's aim stays where it was.
        internal void Kick(float degrees) { if(!AstralSession.Instance.ReducedEffects) recoil=Mathf.Min(recoil+degrees,4); }
        public Vector3 Forward => Quaternion.Euler(0,yaw,0)*Vector3.forward;
        public Vector3 AimDirection => Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
        readonly RaycastHit[] aimHits=new RaycastHit[32];
        public Vector3 SwordSightline(Vector3 chest) => WeaponSightline(chest,100);
        public Vector3 WeaponSightline(Vector3 chest,float reach) => WeaponSightline(chest,reach,out _);
        // distance: from the chest to the point under the reticle (where a converging volley should meet).
        public Vector3 WeaponSightline(Vector3 chest,float reach,out float distance)
        {
            Ray ray=cameraComponent.ViewportPointToRay(new Vector3(.5f,.5f));
            // Without a collider under the reticle, converge where the weapon actually reaches.
            float along=Vector3.Dot(chest-ray.origin,ray.direction);
            float offsetSquared=(ray.GetPoint(along)-chest).sqrMagnitude;
            float closest=Mathf.Max(.05f,along+Mathf.Sqrt(Mathf.Max(0,reach*reach-offsetSquared)));
            int count=Physics.RaycastNonAlloc(ray,aimHits,closest,~0,QueryTriggerInteraction.Ignore);
            // NonAlloc can return an unordered subset in a crowded encounter.
            var hits=count==aimHits.Length ? Physics.RaycastAll(ray,closest,~0,QueryTriggerInteraction.Ignore) : aimHits;
            if(hits!=aimHits) count=hits.Length;
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.distance>=closest || hit.transform.IsChildOf(Target) ||
                    Vector3.Dot(hit.point-chest,ray.direction)<=.05f) continue;
                closest=hit.distance;
            }
            Vector3 offset=ray.GetPoint(closest)-chest;
            distance=offset.magnitude;
            return offset.normalized;
        }
        internal Vector2 CoreViewport { get; private set; }=new Vector2(.5f,.5f);
        internal float CoreScreenRadius { get; private set; }
        internal float InsideShell { get; private set; }
        void Awake()
        {
            cameraComponent=GetComponent<Camera>();baseFov=cameraComponent.fieldOfView;
            if(!GetComponent<AstralPostProcessing>()) gameObject.AddComponent<AstralPostProcessing>();
        }
        void LateUpdate()
        {
            if (!Target) return;
            bool newTarget=Target!=previousTarget;
            if(newTarget)
            {
                if(player && player.Motor) player.Motor.Landed-=OnLanding;
                player=Target.GetComponent<AstralPlayer>();previousTarget=Target;lookAhead=Vector3.zero;
                landingPulse=contactPulse=default;
                hero=Target.GetComponentInChildren<NebulaHeroVisual>();
                hud=AstralSession.Instance.GetComponent<AstralHUD>();
                if(player && player.Motor) player.Motor.Landed+=OnLanding;
            }
            var profile=AstralSession.Instance.Catalog.Movement;
            bool reduced=AstralSession.Instance.ReducedEffects;
            bool menu=AstralHUD.CapturesInput;
            Cursor.lockState=menu ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible=menu;
            float sensitivity=PlayerPrefs.GetFloat("Astral.MouseSensitivity",Sensitivity);
            float inversion=PlayerPrefs.GetInt("Astral.InvertMouse",0)!=0 ? -1 : 1;
            aimBlend=Mathf.MoveTowards(aimBlend,!menu && AimFov>0 ? 1 : 0,Time.deltaTime/.14f);
            float aimed=Mathf.SmoothStep(0,1,aimBlend);
            // Scoped, the mouse turns the view by the same share of the screen as unscoped.
            if(aimFov>.01f) sensitivity*=Mathf.Lerp(1,Mathf.Tan(cameraComponent.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Tan(baseFov*.5f*Mathf.Deg2Rad),.85f);
            if (!menu && !pointerWasFree) { yaw+=Input.GetAxisRaw("Mouse X")*sensitivity; pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*sensitivity*inversion,Mathf.Lerp(-30,-42,aimed),70); }
            pointerWasFree=menu;
            recoil=Mathf.Lerp(recoil,0,1-Mathf.Exp(-11*Time.deltaTime));
            Quaternion rotation=Quaternion.Euler(pitch-recoil,yaw,0);
            Vector3 velocity=player && player.Motor ? player.Motor.Velocity : Vector3.zero;
            // Camera settings: rigid nails the orbit to the hero; otherwise the usual follow plus extra smoothing.
            bool rigid=PlayerPrefs.GetInt("Astral.CameraRigid",0)!=0;
            float softness=rigid ? 0 : Mathf.Clamp01(PlayerPrefs.GetFloat("Astral.CameraSmooth",0));
            // Scoped, the camera does not lead the movement: the reticle stays on what it covers.
            Vector3 lead=rigid ? Vector3.zero : new Vector3(velocity.x,0,velocity.z)*(profile ? profile.CameraLookAhead : .15f)*(1-aimed)*(1+softness*.6f);
            lookAhead=rigid ? Vector3.zero : Vector3.Lerp(lookAhead,Vector3.ClampMagnitude(lead,.85f+softness*.5f),1-Mathf.Exp(-Mathf.Lerp(6,2.2f,softness)*Time.deltaTime));
            Vector3 pivot=Target.position+Vector3.up*1.25f+lookAhead;
            aimFov=Mathf.Lerp(aimFov,menu ? 0 : AimFov,1-Mathf.Exp(-12*Time.deltaTime));
            float scope=Mathf.Clamp01(aimFov/24);
            // Over the right shoulder: closer, a little higher and further aside, so the hero never covers the reticle.
            Vector3 desired=pivot+rotation*new Vector3(.55f+.5f*aimed+.15f*scope,.25f+.12f*aimed,-6+2.6f*aimed+.8f*scope);
            // The camera passes through props and walls instead of being shoved in front of them (which made it
            // jitter); whatever stands between it and the hero turns see-through (CameraOcclusion). Only the open
            // ground still holds it up, so it never looks at the world from below.
            var world=SectorWorld.Instance;
            if(world && world.Layout!=null)
            {
                // Past the world's edge there is nothing to see through to: stay inside the landscape outline.
                if(world.OnLandscape(pivot) && !world.OnLandscape(desired))
                {
                    float inner=0,outer=1;
                    for(int i=0;i<6;i++) { float mid=(inner+outer)*.5f;if(world.OnLandscape(Vector3.Lerp(pivot,desired,mid))) inner=mid;else outer=mid; }
                    desired=Vector3.Lerp(pivot,desired,Mathf.Max(.12f,inner));
                }
                float floor=world.HeightAt(desired)+.45f;
                if(desired.y<floor) desired.y=floor;
            }
            float follow=Mathf.Lerp(18,3.2f,softness);
            orbitPosition=rigid || newTarget ? desired : Vector3.Lerp(orbitPosition,desired,1-Mathf.Exp(-follow*Time.deltaTime));
            occlusion??=new CameraOcclusion();
            occlusion.Update(cameraComponent,orbitPosition,pivot,Target,Time.deltaTime);
            float planar=new Vector2(velocity.x,velocity.z).magnitude;
            float boost=profile && !reduced ? player && player.Motor && player.Motor.Dashing ? profile.DashFov : Mathf.InverseLerp(7,11,planar)*profile.SprintFov : 0;
            movementFov=Mathf.Lerp(movementFov,boost*(1-aimed),1-Mathf.Exp(-7*Time.deltaTime));
            if(menu || reduced) { landingPulse=contactPulse=default;shakeAmplitude=0; }
            float shake=Mathf.Clamp01(PlayerPrefs.GetFloat("Astral.CameraShake",1));
            cameraComponent.fieldOfView=baseFov+movementFov-aimFov+(landingPulse.Value-contactPulse.Value)*shake;
            float depth=!reduced && hud && player==AstralPlayer.Local ? hud.InventoryDepth : 0;
            if(depth<=0)
            {
                transform.SetPositionAndRotation(orbitPosition+ShakeOffset()*shake,rotation);
                return;
            }

            Transform core=hero ? hero.LivingCore : null;
            Vector3 center=core ? core.position : Target.position+Vector3.up*.95f;
            Vector3 inward=center-orbitPosition;
            Vector3 direction=inward.sqrMagnitude>.0001f ? inward.normalized : rotation*Vector3.forward;
            float eased=Mathf.SmoothStep(0,1,depth);
            float travel=1-(1-eased)*(1-eased);
            Vector3 eye=Vector3.Lerp(orbitPosition,center-direction*.04f,travel);
            Quaternion aim=Quaternion.Slerp(rotation,Quaternion.LookRotation(direction),Mathf.SmoothStep(0,1,depth/.54f));
            transform.SetPositionAndRotation(eye,aim);

            // The contents lie in a plane through the core. Project its radius
            // at the current eye distance, including when terrain shortens the orbit.
            Vector3 projection=cameraComponent.WorldToViewportPoint(center);
            CoreViewport=projection.z>.001f ? new Vector2(projection.x,projection.y) : new Vector2(.5f,.5f);
            Vector3 size=core ? core.lossyScale : Vector3.one*1.3f;
            float radius=.5f*Mathf.Max(size.x,Mathf.Max(size.y,size.z));
            float distanceInRadii=Vector3.Distance(eye,center)/Mathf.Max(.05f,radius);
            CoreScreenRadius=.5f/(Mathf.Tan(cameraComponent.fieldOfView*.5f*Mathf.Deg2Rad)*Mathf.Max(.15f,distanceInRadii));
            InsideShell=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.95f,1.24f,distanceInRadii));
        }
        void OnLanding(float speed)
        {
            var profile=AstralSession.Instance.Catalog.Movement;
            if(profile) landingPulse.Play(Mathf.InverseLerp(6,20,speed)*profile.LandingCameraImpulse,.16f);
        }
        internal void ConfirmWeaponContact(bool hammer,float startsIn,Vector3 direction=default)
        {
            contactPulse.Play(hammer ? 2.6f : 1.8f,hammer ? .16f : .125f,startsIn);
            Shake(hammer ? .12f : .055f,hammer ? .24f : .15f,direction,startsIn);
        }
        CameraOcclusion occlusion;
        void OnDisable() { occlusion?.Clear(); }
        void OnDestroy() { if(player && player.Motor) player.Motor.Landed-=OnLanding;occlusion?.Clear(); }
    }
}
