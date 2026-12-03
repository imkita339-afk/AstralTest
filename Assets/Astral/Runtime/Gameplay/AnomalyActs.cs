using System;
using UnityEngine;

namespace Astral
{
    // The anomalies' own attacks, three for each. One of each may run at a time; everything a client needs to draw one
    // is in AnomalyMove, so the warning on the floor is exactly what the server strikes.
    //   Delin     Wave    he waves his hand three times and every wave sends a flying cut at a hero.
    //             Cage    a square is drawn around a hero and closes; one side has a way out.
    //             Storm   a circle around him fills with cuts.
    //   Intuetur  Still   the eyes close and snap open: whoever moves is struck.
    //             Run     the same, but whoever stands is struck.
    //             Copies  three dark copies rise at the platform's edge and stroke in turn.
    //   Vorat     Pull    it draws everyone to its mouth, then snaps it shut.
    //             Dive    it goes under the floor, its shadow follows a hero, it bursts out and a wave runs from there.
    //             Breath  a cone of star fire swept to one side; close to it and behind it nothing burns.
    public enum AnomalyAct : byte { None, Wave, Cage, Storm, Still, Run, Copies, Pull, Dive, Breath }

    public struct AnomalyMove
    {
        public AnomalyAct Kind;
        public sbyte Side;         // the cage's open side (0..3), the way the breath sweeps (-1, 1)
        public double At;          // the first strike; the warning runs before it
        public Vector3 From;       // where it comes from or lies
        public float Turn;         // its own turn, degrees
        public Vector3 Yaw;        // the three waves' or copies' directions, AnomalyActs.Unset until they are aimed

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

        // Seconds of warning before the first strike and from it to the end.
        public static float Warn(AnomalyAct kind) => kind switch
        {
            AnomalyAct.Wave => .85f,AnomalyAct.Cage => .75f,AnomalyAct.Storm => 1.3f,AnomalyAct.Still => 1.8f,AnomalyAct.Run => 1.8f,
            AnomalyAct.Copies => 1.2f,AnomalyAct.Pull => 2.3f,AnomalyAct.Dive => 2.8f,_ => 1.05f
        };
        public static float Lasts(AnomalyAct kind) => kind switch
        {
            AnomalyAct.Wave => WaveStep*2+1.3f,AnomalyAct.Cage => 2.1f,AnomalyAct.Storm => StormStep*StormCuts,AnomalyAct.Still => .55f,AnomalyAct.Run => .55f,
            AnomalyAct.Copies => CopyStep*2+.1f,AnomalyAct.Pull => .35f,AnomalyAct.Dive => 1.05f,_ => 1.45f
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
