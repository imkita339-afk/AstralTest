using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The anomalies' own attacks, five for each. One of each may run at a time (AnomalyRules.Together says which overlap);
    // everything a client needs to draw one is in AnomalyMove, so the warning on the floor is exactly what the server
    // strikes.
    //   Delin     Wave    he waves his hand three times and every wave sends a flying cut at a hero.
    //             Cage    a square is drawn around a hero and closes; one side has a way out.
    //             Storm   a circle around him fills with cuts.
    //             Halves  a line cuts the platform in two; one half is struck, then the other: step over in between.
    //             Dial    a stroke through him turns round like a clock's hand: jump over it.
    //   Intuetur  Still   the eyes close and snap open: whoever moves is struck.
    //             Run     the same, but whoever stands is struck.
    //             Copies  three dark copies rise at the platform's edge and stroke in turn.
    //             Away    the eyes open and burn whoever faces them: turn your back.
    //             Eclipse everything it sees is struck; only the shadows of the other two hide.
    //   Vorat     Pull    it draws everyone to its mouth, then snaps it shut.
    //             Dive    it goes under the floor, its shadow follows a hero, it bursts out and a wave runs from there.
    //             Breath  a cone of star fire swept to one side; close to it and behind it nothing burns.
    //             Shower  stars fall where every hero has just stood: never stop, never turn back.
    //             Bond    a thread of stars: a lone hero runs to the star it leads to, two tied heroes run to each other.
    // In a group Still and Run ask one of the heroes for the opposite (AnomalyMove.Other).

    public struct AnomalyMove
    {
        public AnomalyAct Kind;
        public sbyte Side;         // the cage's open side (0..3), the way the breath sweeps (-1, 1)
        public double At;          // the first strike; the warning runs before it
        public Vector3 From;       // where it comes from or lies
        public float Turn;         // its own turn, degrees
        public Vector3 Yaw;        // the three waves' or copies' directions, AnomalyActs.Unset until they are aimed
        public ulong Prey,Other;   // Bond: who is tied, and to whom (0: to the star at From); Still, Run: who does the opposite

        public bool On => Kind!=AnomalyAct.None;
    }

    public static class AnomalyActs
    {
        public const float Unset=-1000;
        public const float WaveStep=.55f,WaveLock=.6f,WaveSpeed=27,WaveHalf=1.7f,WaveDamage=16;
        public const float CageWide=4.6f,CageTight=.8f,CageGap=1.45f,CageDamage=26;
        public const float StormRadius=7.5f,StormStep=.26f,StormDamage=7;public const int StormCuts=6;
        public const float JudgeFrom=.2f,JudgeFor=.3f,StillSlack=.4f,RunLeast=.75f,JudgeDamage=22;
        public const float CopyStep=.62f,CopyLock=.8f,CopyDamage=18;
        public const float PullReach=17,PullSpeed=5.4f,PullSnap=4.2f,PullDamage=30;
        public const float DiveSink=.5f,DiveLock=.8f,DiveSpeed=8.6f,DiveRadius=3,DiveDamage=28,WaveRun=11,RingHalf=.6f,RingDamage=14;
        public const float BreathNear=3,BreathLength=15,BreathHalf=17,BreathSweep=130,BreathDamage=24;
        public const float HalvesFlip=1.45f,HalvesDamage=26;
        public const float DialSpeed=68,DialTurn=4.7f,DialHalf=.42f,DialFrom=1.2f,DialHop=.5f,DialDamage=18;
        public const float AwayAngle=80,AwayDamage=24;
        public const float ShadeHalf=1.9f,EclipseDamage=32;
        public const float StarStep=.42f,StarDelay=.85f,StarRadius=2.1f,StarDamage=16;public const int Stars=7;
        public const float BondReach=3.3f,BondDamage=28;

        // Seconds of warning before the first strike and from it to the end.
        public static float Warn(AnomalyAct kind) => kind switch
        {
            AnomalyAct.Wave => .85f,AnomalyAct.Cage => .75f,AnomalyAct.Storm => 1.3f,AnomalyAct.Still => 1.8f,AnomalyAct.Run => 1.8f,
            AnomalyAct.Copies => 1.2f,AnomalyAct.Pull => 2.3f,AnomalyAct.Dive => 2.8f,
            AnomalyAct.Halves => 1.7f,AnomalyAct.Dial => 1.3f,AnomalyAct.Away => 1.9f,AnomalyAct.Eclipse => 2.6f,AnomalyAct.Shower => .8f,AnomalyAct.Bond => 3,_ => 1.05f
        };
        public static float Lasts(AnomalyAct kind) => kind switch
        {
            AnomalyAct.Wave => WaveStep*2+1.3f,AnomalyAct.Cage => 2.1f,AnomalyAct.Storm => StormStep*StormCuts,AnomalyAct.Still => .55f,AnomalyAct.Run => .55f,
            AnomalyAct.Copies => CopyStep*2+.1f,AnomalyAct.Pull => .35f,AnomalyAct.Dive => 1.05f,
            AnomalyAct.Halves => HalvesFlip+.35f,AnomalyAct.Dial => DialTurn,AnomalyAct.Away => .5f,AnomalyAct.Eclipse => .5f,AnomalyAct.Shower => StarStep*(Stars-1)+StarDelay+.1f,AnomalyAct.Bond => .35f,_ => 1.45f
        };
        // 0..1 of the warning, 0..1 of what follows it.
        public static float Warned(in AnomalyMove m,double now) => Mathf.Clamp01(1-(float)(m.At-now)/Warn(m.Kind));
        public static float Done(in AnomalyMove m,double now) => Mathf.Clamp01((float)(now-m.At)/Lasts(m.Kind));

        public static Vector3 Ahead(float yaw) => Quaternion.AngleAxis(yaw,Vector3.up)*Vector3.forward;
        public static double WaveAt(in AnomalyMove m,int k) => m.At+k*WaveStep;
        public static double CopyAt(in AnomalyMove m,int k) => m.At+k*CopyStep;
        // Half the cage's side.
        public static float CageHalf(in AnomalyMove m,double now) => Mathf.Lerp(CageWide,CageTight,Done(m,now));
        // A copy stands on the platform's edge.
        public static Vector3 Copy(in AnomalyState s,in AnomalyMove m,int k) => s.Center+Ahead(m.Turn+k*120)*(Mathf.Min(s.Radius,15)-1.2f);
        // How far under the floor the Maw is.
        public static float Under(in AnomalyMove m,double now)
        {
            if(m.Kind!=AnomalyAct.Dive) return 0;
            float t=(float)(now-m.At);
            return t>=.1f ? 0 : t>0 ? 1-t/.1f : Mathf.Clamp01((t+Warn(AnomalyAct.Dive))/DiveSink);
        }
        public static float DialYaw(in AnomalyMove m,double now) => m.Turn+m.Side*DialSpeed*Mathf.Max(0,(float)(now-m.At));
        // Which half of the platform a point lies in (the first struck is Side).
        public static int HalfOf(in AnomalyMove m,Vector3 at) => Vector3.Dot(at-m.From,Ahead(m.Turn))>=0 ? 1 : -1;
        // The eclipse: where Delin and Vorat stand (they keep still for it), and who is in their shadow.
        public static Vector3 Shade(in AnomalyMove m,int i) => i==0 ? new Vector3(m.Yaw.x,m.From.y,m.Yaw.y) : new Vector3(m.Yaw.z,m.From.y,m.Turn);
        public static Vector3 ShadeWay(in AnomalyMove m,int i) { Vector3 d=Shade(m,i)-m.From;d.y=0;return d.sqrMagnitude>.01f ? d.normalized : Vector3.forward; }
        public static bool Shaded(in AnomalyMove m,Vector3 at)
        {
            for(int i=0;i<2;i++)
            {
                Vector3 d=ShadeWay(m,i),o=at-Shade(m,i);o.y=0;
                if(Vector3.Dot(o,d)>0 && Mathf.Abs(Vector3.Dot(o,Vector3.Cross(Vector3.up,d)))<=ShadeHalf) return true;
            }
            return false;
        }
        // What a look asks of this hero.
        public static AnomalyAct Order(in AnomalyMove m,ulong hero) =>
            m.Other==0 || m.Other!=hero || m.Kind!=AnomalyAct.Still && m.Kind!=AnomalyAct.Run ? m.Kind : m.Kind==AnomalyAct.Still ? AnomalyAct.Run : AnomalyAct.Still;
        public static bool Looks(AnomalyAct act) => act==AnomalyAct.Still || act==AnomalyAct.Run || act==AnomalyAct.Away;
        public static float BreathYaw(in AnomalyMove m,double now) => m.Turn+m.Side*BreathSweep*(Done(m,now)-.5f);
        // Where the Maw's pull carries a hero standing here (metres a second).
        public static Vector3 Pull(in AnomalyMove m,Vector3 at,double now)
        {
            if(m.Kind!=AnomalyAct.Pull || now>=m.At) return Vector3.zero;
            Vector3 d=m.From-at;d.y=0;float far=d.magnitude;
            return far<1.6f || far>PullReach ? Vector3.zero : d/far*Mathf.Lerp(1.5f,PullSpeed,Warned(m,now));
        }
    }
}
