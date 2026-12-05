using UnityEngine;

namespace Astral
{
    // All poses use the gameplay frame: feet at zero, +Z along the replicated aim, blade along +Y.
    public static class SwordAttackAnimation
    {
        static readonly BladePose LowGuard = new BladePose(new Vector3(.69f,.83f,.03f),
            new Vector3(-.14f,.10f,1),Vector3.up);
        static readonly BladePose ThrustGuard = new BladePose(new Vector3(0,.92f,.28f),Vector3.forward,Vector3.up);
        internal const float ThrustExtension=1.01f;
        static readonly BladePose Point = new BladePose(new Vector3(0,.92f,ThrustExtension),Vector3.forward,Vector3.up);

        static float Ease(float a,float b,float phase) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,phase));

        public static BladePose Pose(SwordStroke stroke,float phase,bool katana,float length,float arc) =>
            Pose(stroke,phase,katana,length,arc,SwordMotion.Scabbard,1);

        internal static BladePose Pose(SwordStroke stroke,float phase,bool katana,float length,float arc,BladePose scabbard,float bladeScale)
        {
            switch(stroke.Action)
            {
                case SwordAction.Slash:
                    return Slash(stroke.Combo,phase,katana,arc);
                case SwordAction.Charge:
                    if(!katana) return BladePose.Blend(SwordMotion.Ready,LowGuard,Ease(0,.84f,phase));
                    if(phase<.40f) return BladePose.Blend(SwordMotion.Ready,Sheathed(scabbard,length,0,bladeScale),Ease(0,.40f,phase));
                    return Sheathed(scabbard,length,Ease(.40f,.96f,phase),bladeScale);
                case SwordAction.Thrust:
                    if(stroke.Blink) return DrawCut(stroke,phase,length,arc,scabbard,bladeScale);
                    if(phase<SwordMotion.ThrustStart)
                        return BladePose.Blend(LowGuard,ThrustGuard,Ease(0,SwordMotion.ThrustStart,phase));
                    if(stroke.Hit && phase>=stroke.ContactPhase)
                    {
                        var contact=BladePose.Blend(ThrustGuard,Point,Ease(SwordMotion.ThrustStart,SwordMotion.ThrustEnd,stroke.ContactPhase));
                        return BladePose.Blend(contact,SwordMotion.Ready,Ease(stroke.ContactPhase,1,phase));
                    }
                    if(phase<SwordMotion.ThrustEnd)
                        return BladePose.Blend(ThrustGuard,Point,Ease(SwordMotion.ThrustStart,SwordMotion.ThrustEnd,phase));
                    return BladePose.Blend(Point,SwordMotion.Ready,Ease(SwordMotion.ThrustEnd,1,phase));
                default:
                    return SwordMotion.Ready;
            }
        }

        static BladePose Sheathed(BladePose pose,float length,float insertion,float bladeScale)
        {
            pose.Grip-=pose.Axis*(Mathf.Lerp(length,SwordMotion.EdgeStart,insertion)*bladeScale);
            return pose;
        }

        static BladePose Slash(int combo,float phase,bool katana,float arc)
        {
            float start=SwordMotion.SlashStart,end=SwordMotion.SlashEnd;
            if(phase<start) return BladePose.Blend(SwordMotion.Ready,Cut(combo,0,katana,arc),Ease(0,start,phase));
            if(phase<=end) return Cut(combo,Ease(start,end,phase),katana,arc);

            // Follow through a few degrees beyond contact, then recover the wrist.
            const float settle=.80f;
            if(phase<settle) return Cut(combo,1+.045f*Ease(end,settle,phase),katana,arc);
            return BladePose.Blend(Cut(combo,1.045f,katana,arc),SwordMotion.Ready,Ease(settle,1,phase));
        }

        static BladePose Cut(int combo,float t,bool katana,float arc)
        {
            float roll=katana ? 11 : 19;
            float yaw,pitch;
            Vector3 grip;
            bool overhead=combo==2;
            if(overhead)
            {
                yaw=Mathf.LerpUnclamped(21,-16,t);
                pitch=Mathf.LerpUnclamped(-100,38,t);
                grip=Vector3.LerpUnclamped(new Vector3(.40f,1.71f,.14f),new Vector3(-.06f,.77f,.81f),t);
            }
            else
            {
                float side=combo==0 ? 1 : -1;
                yaw=side*(t-.5f)*(arc+32);
                pitch=combo==0 ? Mathf.LerpUnclamped(-roll,11,t) : Mathf.LerpUnclamped(18,-21,t);
                float angle=yaw*Mathf.Deg2Rad;
                grip=new Vector3(.12f+.74f*Mathf.Sin(angle),
                    1.02f-.57f*Mathf.Sin(pitch*Mathf.Deg2Rad),.32f+.55f*Mathf.Cos(angle));
            }
            Quaternion bearing=Quaternion.Euler(pitch,yaw,0);
            Vector3 axis=bearing*Vector3.forward;
            Vector3 edge=bearing*(overhead ? Vector3.down : combo==0 ? Vector3.right : Vector3.left);
            return new BladePose(grip,axis,edge);
        }

        static BladePose DrawCut(SwordStroke stroke,float phase,float length,float arc,BladePose sheath,float bladeScale)
        {
            float blink=SwordMotion.BlinkPhase;
            var closed=Sheathed(sheath,length,1,bladeScale);
            var cracked=Sheathed(sheath,length,.92f,bladeScale);
            if(phase<SwordMotion.ThrustStart)
                return BladePose.Blend(stroke.Combo==0 ? closed : SwordMotion.Ready,cracked,Ease(0,SwordMotion.ThrustStart,phase));
            // The blade clears the mouth as the silhouette disappears. The exit pose already cuts across the route.
            int cut=stroke.Combo&1;
            var crossing=Cut(cut,.10f,true,arc);
            if(phase<blink) return BladePose.Blend(cracked,crossing,Ease(SwordMotion.ThrustStart,blink,phase));
            if(phase<=SwordMotion.ThrustEnd)
                return Cut(cut,Mathf.Lerp(.10f,1,Ease(blink,SwordMotion.ThrustEnd,phase)),true,arc);
            return BladePose.Blend(Cut(cut,1,true,arc),SwordMotion.Ready,Ease(SwordMotion.ThrustEnd,1,phase));
        }
    }
}
