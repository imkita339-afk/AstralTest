using System;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // One attack of Karax on the floor (KaraxCombos says which and when). The server strikes with exactly this, and
    // every client draws its warning and its effect from the same numbers (KaraxArenaVisual.Strikes).
    //   Wave    From its start, To its way, Size half its width, A the claw
    //   Snap    To the point                     Comet   To the point
    //   Ring    From its centre, Size how far it runs, A the order in a series (0, 1, ...)
    //   Well    To its mouth
    //   Eclipse From his core's foot, A the planets that cast a shadow (a bit each)
    //   Planet  To where it lands, A the planet, B one: a group catches it together
    //   Hand    From its centre, A the arms, Turn the first arm, Size how fast it turns (degrees a second)
    //   Devour  A the planet, Size how much of the hold is done (0..1)
    //   Beam    A and B the planets
    public struct KaraxStrike : INetworkSerializeByMemcpy, IEquatable<KaraxStrike>
    {
        public ushort Id;
        public KaraxAct Kind;
        public byte A,B;
        public double Born,At,Until;   // the warning starts, the strike, its end
        public Vector3 From,To;
        public float Turn,Size;

        public bool Equals(KaraxStrike o) => Id==o.Id && Kind==o.Kind && A==o.A && B==o.B && Born==o.Born && At==o.At && Until==o.Until &&
            From==o.From && To==o.To && Turn==o.Turn && Size==o.Size;
        public override bool Equals(object o) => o is KaraxStrike k && Equals(k);
        public override int GetHashCode() => Id;

        public bool Live(double now) => now>=At && now<=Until;
        // 0..1 of the warning, 0..1 of what follows it.
        public float Warned(double now) => Mathf.Clamp01((float)((now-Born)/Math.Max(.01,At-Born)));
        public float Done(double now) => Mathf.Clamp01((float)((now-At)/Math.Max(.01,Until-At)));
    }

    public static class KaraxStrikes
    {
        public const float WaveSpeed=5.2f,WaveThick=1.2f,WaveHeight=3.3f,WaveDamage=20;
        public const float SnapReach=4.8f,SnapRadius=2.4f,SnapDamage=20;
        public const float RingSpeed=9.5f,RingHalf=.65f,RingClear=.5f,RingDamage=17,RingStart=2.6f;
        public const float CometRadius=1.95f,CometDamage=15;
        public const float WellReach=17,WellPull=5.1f,WellMouth=4.7f,WellDamage=34;
        public const float EclipseDamage=42,ShadeHalf=1.95f,ShadeNear=1.3f;
        public const float PlanetRadius=4.6f,PlanetDamage=36;
        public const float HandHalf=.55f,HandClear=.55f,HandDamage=18,HandAgain=1.3f,HandTime=7.5f,HandTurn=25;
        public const float BeamHalf=.38f,BeamClear=.6f,BeamDamage=16,BeamWarn=.9f;

        // How fast a wall runs grows with the phases.
        public static float WavePace(int phase) => WaveSpeed*(.9f+.1f*phase);
        public static Vector3 Ahead(float yaw) => Quaternion.AngleAxis(yaw,Vector3.up)*Vector3.forward;
        // Distance a wall or a ring has run (Turn holds its speed).
        public static float Front(in KaraxStrike k,double now) => k.Kind==KaraxAct.Ring ? RingStart+(float)Math.Max(0,now-k.At)*RingSpeed : (float)Math.Max(0,now-k.At)*k.Turn;
        // An arm of the hand: it starts slowly, so its way is seen.
        public static float HandYaw(in KaraxStrike k,int arm,double now)
        {
            float t=(float)Math.Max(0,now-k.At);
            return k.Turn+k.Size*(t<1 ? t*t*.5f : t-.5f)+arm*360f/Mathf.Max(1,(int)k.A);
        }
        // Whether a planet's shadow covers this point: behind its projection, seen from his core.
        public static bool Shaded(in KaraxStrike k,Vector3 projection,Vector3 point)
        {
            Vector3 d=projection-k.From;d.y=0;float far=d.magnitude;
            if(far<.1f) return false;
            d/=far;Vector3 o=point-k.From;o.y=0;
            return Vector3.Dot(o,d)>far-ShadeNear && Mathf.Abs(o.x*d.z-o.z*d.x)<ShadeHalf;
        }
        // The planet whose shadow holds this point, or -1.
        public static int Shade(in KaraxStrike k,in KaraxState s,Vector3 point,double now)
        {
            for(int i=0;i<KaraxRules.Planets;i++) if((k.A&1<<i)!=0 && Shaded(k,KaraxArena.Projection(s,i,now),point)) return i;
            return -1;
        }
        // Whether a strike touches a hero here at this moment (height: how far above the floor). A shared planet and the
        // shared shadows of an eclipse are weighed by the server, which sees the whole group.
        public static bool Touches(in KaraxStrike k,in KaraxState s,Vector3 at,float height,double now)
        {
            if(now<k.At || now>k.Until) return false;
            Vector3 o=at-k.From;o.y=0;Vector3 m=at-k.To;m.y=0;
            switch(k.Kind)
            {
                case KaraxAct.Wave: return height<=WaveHeight && Mathf.Abs(Vector3.Dot(o,k.To)-Front(k,now))<=WaveThick*.5f+.4f && Mathf.Abs(o.x*k.To.z-o.z*k.To.x)<=k.Size;
                case KaraxAct.Ring: return height<RingClear && Front(k,now)<=k.Size && Mathf.Abs(o.magnitude-Front(k,now))<=RingHalf;
                case KaraxAct.Snap: return now<=k.At+.12 && height<3.2f && m.magnitude<=SnapRadius;
                case KaraxAct.Comet: return now<=k.At+.12 && height<3.2f && m.magnitude<=CometRadius;
                case KaraxAct.Planet: return now<=k.At+.12 && height<3.2f && m.magnitude<=PlanetRadius;
                case KaraxAct.Well: return now<=k.At+.12 && height<3.2f && m.magnitude<=WellMouth;
                case KaraxAct.Eclipse: return now<=k.At+.12 && Shade(k,s,at,now)<0;
                case KaraxAct.Hand:
                    if(height>HandClear || o.magnitude>s.Radius+2) return false;
                    for(int a=0;a<k.A;a++) { Vector3 d=Ahead(HandYaw(k,a,now));if(Vector3.Dot(o,d)>=-.3f && Mathf.Abs(o.x*d.z-o.z*d.x)<=HandHalf+.3f) return true; }
                    return false;
                case KaraxAct.Beam: return height<=BeamClear && KaraxArena.SegmentDistance(at,KaraxArena.Projection(s,k.A,now),KaraxArena.Projection(s,k.B,now))<=BeamHalf+.38f;
                default: return false;
            }
        }
        public static float Damage(KaraxAct act) => act switch
        {
            KaraxAct.Wave => WaveDamage,KaraxAct.Ring => RingDamage,KaraxAct.Snap => SnapDamage,KaraxAct.Comet => CometDamage,KaraxAct.Planet => PlanetDamage,
            KaraxAct.Well => WellDamage,KaraxAct.Eclipse => EclipseDamage,KaraxAct.Hand => HandDamage,KaraxAct.Beam => BeamDamage,_ => 0
        };
        // Where a black hole carries a hero standing here (metres a second).
        public static Vector3 Pull(in KaraxStrike k,Vector3 at,double now)
        {
            if(k.Kind!=KaraxAct.Well || now<k.Born || now>=k.At) return Vector3.zero;
            Vector3 d=k.To-at;d.y=0;float far=d.magnitude;
            if(far<.8f || far>WellReach) return Vector3.zero;
            return d/far*Mathf.Lerp(1.2f,WellPull,k.Warned(now))*Mathf.Clamp01((WellReach-far)/4);
        }
    }
}
