using UnityEngine;

namespace Astral
{
    public sealed partial class NebulaHeroVisual
    {
        enum Grip { Free, Handle, Trigger, Support, String, Open }

        static readonly string[] Digits={"Thumb","Index","Middle","Ring","Little"};
        // Thumb to little finger. The firing finger and the two fingers on the string move separately.
        static readonly float[,] FingerCurls={
            {0,0,0,0,0}, {.78f,.84f,.90f,.93f,.86f}, {.81f,.24f,.90f,.94f,.87f},
            {.68f,.65f,.73f,.80f,.76f}, {.73f,.87f,.82f,.35f,.27f}, {.06f,.04f,.05f,.08f,.12f}
        };
        readonly SkinnedMeshRenderer[] gloves=new SkinnedMeshRenderer[2];
        readonly int[,,] fingerShapes=new int[2,5,2];
        readonly float[,] fingerCurl=new float[2,5];
        readonly Grip[] handGrip=new Grip[2];
        readonly float[] gripWeight=new float[2];

        void BindGlove(int hand,Transform piece)
        {
            var skin=piece.GetComponent<SkinnedMeshRenderer>();
            if(!skin) { Debug.LogError("Astral: missing articulated glove on "+piece.name,this);return; }
            for(int d=0;d<Digits.Length;d++)
            {
                int half=skin.sharedMesh.GetBlendShapeIndex(Digits[d]+"Half");
                int full=skin.sharedMesh.GetBlendShapeIndex(Digits[d]+"Curl");
                if(half<0 || full<0) { Debug.LogError("Astral: missing "+Digits[d]+" shapes on "+piece.name,this);return; }
                fingerShapes[hand,d,0]=half;fingerShapes[hand,d,1]=full;
            }
            gloves[hand]=skin;
        }

        // The hand anchor remains the physical contact point. Offset the glove so the handle
        // passes between the curved fingers and the palm instead of through the middle of the mesh.
        void GripHand(int hand,Vector3 contact,Vector3 thumbward,Vector3 palmBack,Grip grip,float weight=1)
        {
            var anchor=hands[hand];
            anchor.SetPositionAndRotation(Vector3.Lerp(anchor.position,contact,weight),
                Quaternion.Slerp(anchor.rotation,Quaternion.LookRotation(thumbward,palmBack),weight));
            handGrip[hand]=grip;gripWeight[hand]=weight;
        }

        void PoseFingers(ref Pose p)
        {
            for(int hand=0;hand<2;hand++)
            {
                var glove=gloves[hand];
                if(!glove) continue;
                var grip=handGrip[hand];
                float weight=gripWeight[hand],side=hand==0 ? -1 : 1;
                // The nock sits nearer the index fingertip; a fore-end rests deeper in the palm.
                Vector3 contact=grip==Grip.String ? new Vector3(.057f,-.058f,.016f) :
                    new Vector3(.019f,grip==Grip.Support ? -.052f : -.047f,0);
                contact.x*=side;
                glove.transform.localPosition=grip==Grip.Free || grip==Grip.Open ? Vector3.zero : -contact*(OutfitScale*weight);
                float blend=p.Dt>0 ? 1-Mathf.Exp(-18*p.Dt) : 1;
                for(int d=0;d<Digits.Length;d++)
                {
                    float ripple=Mathf.Sin(p.Time*(1.55f+d*.12f)+d*.74f+hand*1.6f);
                    float loose=.20f+.024f*d+.12f*ripple*p.Calm+.30f*p.Run+
                        .13f*p.Walk*Mathf.Sin(p.Gait+d*.22f+hand*Mathf.PI);
                    loose=Mathf.Lerp(loose,.08f+.016f*d,p.Air);
                    loose+=p.Dash*.32f+p.Landing*.22f+characterMotion.Hands*.13f*ripple;
                    float held=FingerCurls[(int)grip,d];
                    if(grip==Grip.Trigger && d==1) held+=.46f*Mathf.Clamp01(gunRecoil);
                    float target=grip==Grip.Free ? loose : Mathf.Lerp(loose,held,weight);
                    float curl=fingerCurl[hand,d]=Mathf.Lerp(fingerCurl[hand,d],Mathf.Clamp01(target),blend);
                    glove.SetBlendShapeWeight(fingerShapes[hand,d,0],(1-Mathf.Abs(2*curl-1))*100);
                    glove.SetBlendShapeWeight(fingerShapes[hand,d,1],Mathf.Max(0,2*curl-1)*100);
                }
            }
        }
    }
}
