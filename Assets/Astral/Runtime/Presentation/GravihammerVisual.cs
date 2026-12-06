using UnityEngine;

namespace Astral
{
    public sealed partial class GravihammerVisual : MonoBehaviour
    {
        readonly SwingEdgeTracker hammerEdge=new SwingEdgeTracker();
        AstralPlayer owner;
        Transform model,grip,offhand,core,orbit,motes,headOrigin,leftImpact,rightImpact;
        GameObject equippedPrefab;
        WeaponVfxBinding matter;
        bool axe,wasVisible,coasting,coastingSpin;
        float modelScale,carrierScale;
        Quaternion frame,flightFrame;
        Vector3 pivot,emptyLead,emptySupport,flightCenter;
        HammerAction previousAction;
        int previousSequence;
        double coastBegan;
        float coastDuration;
        GripPose lastPose,coastFrom;

        public bool Holding { get; private set; }
        internal Transform HeldModel => model && model.gameObject.activeSelf ? model : null;
        internal bool HasSupportGrip => offhand;
        public Vector3 MainHand => Holding ? grip.position : emptyLead;
        public Vector3 OtherHand => Holding && offhand ? offhand.position : emptySupport;
        public bool LightDrive { get; private set; }
        public Vector3 StrikingPoint { get; private set; }
        public Vector3 StrikingNormal { get; private set; }

        // Grip and rotation are measured in the accepted aim frame, relative to the chest.
        // Rotating about the upper wrap keeps two rigidly spaced hands on the shaft.
        struct GripPose
        {
            public Vector3 Grip,Shift;
            public Quaternion Weapon,Body;
            public GripPose(Vector3 hand,Quaternion weapon,Vector3 angles,Vector3 shift)
            { Grip=hand;Weapon=weapon;Body=Quaternion.Euler(angles);Shift=shift; }
            public GripPose InFrame(Quaternion rotation)
            {
                var pose=this;pose.Grip=rotation*Grip;pose.Weapon=rotation*Weapon;return pose;
            }
            public static GripPose Blend(GripPose a,GripPose b,float t)
            {
                a.Grip=Vector3.Lerp(a.Grip,b.Grip,t);a.Weapon=Quaternion.Slerp(a.Weapon,b.Weapon,t);
                a.Body=Quaternion.Slerp(a.Body,b.Body,t);a.Shift=Vector3.Lerp(a.Shift,b.Shift,t);return a;
            }
        }

        public void Initialize(AstralPlayer player) { owner=player; }
        void RebuildModel(GameObject prefab)
        {
            if(model) { model.gameObject.SetActive(false);Destroy(model.gameObject); }
            wasVisible=coasting=false;axe=owner.HammerIsAxe;modelScale=.69f*(axe ? 1.15f : 1);
            equippedPrefab=prefab;model=null;Holding=false;
            if(!prefab) return;
            model=Instantiate(prefab,transform).transform;model.localScale=Vector3.one*modelScale;
            grip=model.Find("Grip_Main");offhand=model.Find("Grip_Offhand");core=model.Find("Core");orbit=model.Find("Orbit");motes=model.Find("Motes");
            headOrigin=model.Find("Core_Origin");matter=AstralWeaponVfx.Bind(headOrigin,owner);
            leftImpact=model.Find("Impact_Left");rightImpact=model.Find("Impact_Right");
            flightCenter=(leftImpact.localPosition+rightImpact.localPosition)*.5f;
        }

        Vector3 Face(int side) => (side<0 ? leftImpact : rightImpact).localPosition;
        Vector3 AimLocal(Vector3 world) => Quaternion.Inverse(frame)*(world-pivot)/carrierScale;
        GripPose WithAnchor(GripPose pose,Vector3 localAnchor,Vector3 at)
        {
            pose.Grip=at-pose.Weapon*((localAnchor-grip.localPosition)*modelScale);return pose;
        }

        public void Animate(float time,Vector3 velocity,Transform leadingHand,Transform supportHand)
        {
            var prefab=owner.HammerSpec.ModelFor(owner.HammerSpecialization.Value,owner.HammerTechnique.Value);
            if(prefab!=equippedPrefab) RebuildModel(prefab);
            DrawCarapace(owner.IsSpawned && owner.Health.Value>0 && owner.CarapaceActive);
            if(!model) return;
            bool visible=owner.IsSpawned && owner.Health.Value>0 && owner.Form.Value==Astral.Core.WeaponForm.Heavy;
            model.gameObject.SetActive(visible);Holding=visible;LightDrive=false;GroundPlanted=false;
            if(!visible) { HideSweepRibbons();wasVisible=coasting=false;return; }

            var state=owner.Hammer.Value;double now=owner.PresentationTime;
            var action=owner.HammerBusy ? state.Action : HammerAction.Idle;
            if(!axe || (action!=HammerAction.Spin && action!=HammerAction.Heavy)) HideSweepRibbons();
            var carrier=transform.parent;
            Vector3 previousPivot=pivot;
            pivot=transform.position;carrierScale=Mathf.Max(.001f,Mathf.Abs(transform.lossyScale.y));
            if(wasVisible && Time.deltaTime>.0001f)
            {
                Vector3 observed=(pivot-previousPivot)/Time.deltaTime;
                if(observed.sqrMagnitude<=25*25) velocity=observed;
            }
            emptySupport=supportHand.position;
            Vector3 aim=action==HammerAction.Charge ? owner.HammerChargeAim : state.Aim;
            frame=action==HammerAction.Idle || aim.sqrMagnitude<.001f ? owner.transform.rotation : Quaternion.LookRotation(aim);
            if(action==HammerAction.Throw)
            {
                if(!wasVisible || previousSequence!=state.Sequence)
                {
                    flightFrame=frame;wingSpinOffset=Quaternion.identity;catchingWings=false;
                }
                frame=flightFrame;
            }
            var rest=new GripPose(new Vector3(.54f,-.12f,.43f),Quaternion.Euler(-12,0,-25),Vector3.zero,Vector3.zero)
                .InFrame(Quaternion.Inverse(frame)*transform.rotation);
            int side=action==HammerAction.Light && (state.Combo&1)!=0 ? -1 : 1;
            var trail=HammerTrail.None;
            var pose=rest;
            switch(action)
            {
                case HammerAction.Light: pose=Ordinary(state,now,velocity,rest,side,ref trail);break;
                case HammerAction.Charge: pose=Raise(rest,owner.HammerCharge);break;
                case HammerAction.Heavy when axe:
                case HammerAction.Spin: pose=Sweep(state,now,rest,ref trail);break;
                case HammerAction.Heavy:
                case HammerAction.Falling: pose=Slam(state,now,rest,ref trail);break;
                case HammerAction.Throw: pose=Throw(state,now,rest,ref trail);break;
            }

            // The server can release a spin or cancel a charge directly into idle.
            // Carry the last displayed grip in the moving player's frame through that handover.
            Quaternion toOwner=Quaternion.Inverse(owner.transform.rotation)*frame;
            if(wasVisible && action!=previousAction && (previousAction==HammerAction.Spin || previousAction==HammerAction.Charge))
            {
                coastingSpin=previousAction==HammerAction.Spin;
                coastDuration=action==HammerAction.Idle || action==HammerAction.Charge ? .24f : .08f;
                coastFrom=lastPose;coastBegan=action==HammerAction.Idle ? now : state.Began;coasting=true;
            }
            if(LightDrive || !Holding || state.Resolved) coasting=false;
            if(coasting)
            {
                float t=Mathf.Clamp01((float)(now-coastBegan)/coastDuration);
                var carry=coastFrom;
                if(coastingSpin)
                {
                    Quaternion turn=Quaternion.AngleAxis(SpinSpeed*coastDuration*(t-.5f*t*t),Vector3.up);
                    carry=carry.InFrame(turn);carry.Body=turn*carry.Body;carry.Shift=turn*carry.Shift;
                }
                pose=GripPose.Blend(carry.InFrame(Quaternion.Inverse(toOwner)),pose,Ease(t));
                coasting=t<1;
            }
            lastPose=pose.InFrame(toOwner);previousAction=action;previousSequence=state.Sequence;wasVisible=true;
            carrier.position+=frame*(pose.Shift*carrierScale);
            if(action==HammerAction.Charge || action==HammerAction.Light)
            {
                float align=action==HammerAction.Charge ? Ease(owner.HammerCharge/.24f) :
                    Mathf.Min(Ease((float)(now-state.Began)/.12f),Ease((float)(state.Ends-now)/.14f));
                carrier.rotation=Quaternion.Slerp(carrier.rotation,frame,align)*pose.Body;
            }
            else carrier.localRotation*=pose.Body;
            Quaternion worldRotation=frame*pose.Weapon;
            model.SetPositionAndRotation(pivot+frame*(pose.Grip*carrierScale)-worldRotation*Vector3.Scale(grip.localPosition,model.lossyScale),worldRotation);
            leadingHand.position=MainHand;supportHand.position=OtherHand;
            StrikingPoint=model.TransformPoint(Face(side));StrikingNormal=model.right*side;

            bool reduced=PlanetVfxStyle.Reduced;
            if(core) { core.localRotation=Quaternion.Euler(0,reduced ? 0 : time*24,0);core.localScale=Vector3.one*(reduced ? 1 : 1+Mathf.Sin(time*2)*.025f); }
            if(orbit) orbit.localRotation=Quaternion.Euler(reduced ? 0 : Mathf.Sin(time*.8f)*8,0,0);
            if(motes) { motes.gameObject.SetActive(!reduced);motes.localRotation=Quaternion.Euler(0,time*-17,0); }
            if(matter)
            {
                bool spinReady=action==HammerAction.Spin && now-state.Began<.18;
                matter.SetCharge(spinReady ? 1 : owner.HammerCharge,owner.HammerReady || spinReady,action==HammerAction.Charge || spinReady);
                // The ribbon spreads across the swinging haft in its actual attack plane.
                matter.Stroke(trail,Holding ? StrikingPoint : model.TransformPoint(flightCenter),Holding ? model.up : frame*Vector3.right,state.Sequence,state.Ricochets);
            }
            // Stardust and wind shed by the hammer head while a stroke trail is live.
            Vector3 swingTip=Holding ? StrikingPoint : model.TransformPoint(flightCenter);
            Color swingTint=trail==HammerTrail.Face || trail==HammerTrail.Blade || trail==HammerTrail.Return ? new Color(1,.72f,.4f) : new Color(.76f,.52f,1);
            hammerEdge.Sample(state.Sequence,Holding ? model.position : swingTip,swingTip,trail!=HammerTrail.None,swingTint,
                trail==HammerTrail.Slam || trail==HammerTrail.Plunge || trail==HammerTrail.Spin ? 1.6f : 1.2f,PlanetVfxStyle.Opacity(owner));
        }

        GripPose Ordinary(HammerState state,double now,Vector3 carrierVelocity,GripPose rest,int side,ref HammerTrail trail)
        {
            var swing=HammerLightMotion.Evaluate(now,state.Began,state.HitAt,state.Ends,state.Combo,axe);
            var cut=rest;
            cut.Weapon=HammerLightMotion.FaceRotation(swing,side,Quaternion.Inverse(frame)*carrierVelocity/carrierScale);
            cut=WithAnchor(cut,Face(side),swing.FacePosition);
            var pose=GripPose.Blend(rest,cut,swing.Weight);
            if(!swing.Driving && now<state.HitAt)
            {
                // The hands draw the haft down and out while the heavy head still lags.
                float load=Mathf.Clamp01((float)((now-state.Began)/((state.HitAt-state.Began)*(1-HammerLightMotion.DriveShare))));
                pose.Grip=Vector3.Lerp(rest.Grip,cut.Grip,Ease(load/.90f));
                pose.Grip.y-=Mathf.Sin(load*Mathf.PI)*.14f;
            }
            pose.Body=Quaternion.Euler(swing.BodyPitch,swing.BodyYaw,swing.BodyRoll);pose.Shift=swing.BodyShift;
            if(axe)
            {
                // The wider head puts the haft further to the side at contact. Brace
                // towards the two wraps while the feet and cutting edge keep their paths.
                Vector3 hands=pose.Grip+pose.Weapon*((offhand.localPosition-grip.localPosition)*(.5f*modelScale));
                Vector3 reach=Vector3.ProjectOnPlane(hands-pose.Shift,Vector3.up);
                Vector3 lean=Vector3.ClampMagnitude(reach-Vector3.ClampMagnitude(reach,1.25f),.55f)*swing.Weight;
                pose.Shift+=lean+Vector3.down*(lean.magnitude*.09f);
                pose.Body*=Quaternion.Euler(lean.z*14,0,-lean.x*18);
            }
            LightDrive=swing.Driving;
            if(swing.Driving && swing.SpeedFraction>.13f) trail=axe ? HammerTrail.Blade : HammerTrail.Face;
            return pose;
        }
    }
}
