using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // The three anomalies of the Waste Chute: the Bent, the Watcher and the Maw hold the sorting platform together
    // and cover one another. The Watcher's shadow lies on the Bent's flank, the Maw circles in front of the Watcher,
    // the Bent's white seam stands in front of the Maw.
    //
    // The floor has three lanes with a walkway between them. In a cycle the Bent draws a seam in the air with one finger
    // and it burns into a lane; the seam is dark. The Watcher aims its narrow line at a hero: whoever it follows has to
    // stand so that the line runs through the dark seam and sets it alight, while the Maw hunts. Then the Watcher leads a
    // ring after a hero and, when its eyes go out, leaves the hero's motionless double there (the shadow leaves the
    // Bent's flank for it); the Maw shows a wide strip and rushes at the double, tearing every burning seam on its way.
    // It goes through a dark one as if it were not there. With the phase's seams torn all three lie open at once, and
    // fight back: the Bent draws cuts under the heroes' feet, the Watcher strokes in fans, the Maw bites and lunges, and
    // every few beats two of them strike together.
    //   I   one seam in the middle lane, the double is set behind it: the fight shows itself.
    //   II  one seam in a side lane, the ring follows the hero; a miss repeats with the same seam.
    //   III two seams in neighbouring lanes, two charges; the Watcher changes its place between the lines.
    //   IV  two seams in one lane, one charge through both.
    // From III on a burning seam goes dark again unless the other one catches fire in time, and the Maw turns round after
    // its charge and runs once more. Two heroes or more (AnomalyRules.Pairs) are asked to work together: the Watcher
    // strokes at two of them at once (a lone seam wants both lines), and the ring stands midway between the two it holds.
    // Every bar stops at the phase's mark (75, 50, 25, 5%); the next phase comes when all three stand on it. With all
    // three on 5% the next charge through both seams breaks the bond and kills them together. When the bars drift apart
    // the healthiest lend their guard to the most wounded (AnomalyRules.Balance).
    public enum AnomalyMode : byte { Intro, Skirmish, Carve, Ignite, Mark, Charge, Rest, Open, Turn, Finale }
    public enum AnomalyEvent : byte { Seam, Eyes, Rush, Tear, Miss, Open, Link, Release, Phase, Floor, Restore, Finale, Line, Lunge, Sting, Lit, Dark, Slash, Bite, Act, Judged, Half, Cooled, Return, Star, Bond }

    public struct AnomalyState : INetworkSerializeByMemcpy
    {
        public byte Phase;                 // 1..4 (0 before the first tick)
        public AnomalyMode Mode;
        public double ModeAt,Until;
        public Vector3 Center,Axis;        // the platform: its lanes run along Axis ...
        public float Radius,Gap;           // ... Gap apart
        // Seams: ends, how many there are, which are drawn and which torn (a bit per seam).
        public Vector3 A0,B0,A1,B1;
        public byte Seams,Shown,Torn;
        public double ShownAt,TornAt;
        // The seams the Watcher's line has set alight; only those can be torn.
        public byte Lit;
        public double LitAt,CoolAt;        // the one that burns alone goes dark at CoolAt (0: it does not)
        // Carving: the seam being drawn; the finger starts at SlamAt (0: still walking) and runs from A to B in CarveDraw.
        // Hand: the Bent holds the seam with his finger, HandPoint is its middle.
        public byte Carving,Hand;
        public double SlamAt;
        public Vector3 HandPoint;
        // The mark: the ring after a hero (after the middle between two of them) until LockAt, then the double.
        public ulong Hero,Hero2;
        public Vector3 Mark;
        public double LockAt;
        public byte Locked;
        // The charge: shown from the lock, runs from RushAt for RushTime.
        public Vector3 From,To;
        public double RushAt;
        public float RushTime;
        public byte Charge;                // charges of this cycle already spent
        public byte Turned;                // it has turned round and runs back
        // Lighting the seams: whom the next line follows until AimAt (0: nobody), lines left.
        public ulong Aim,Aim2;             // Aim2: the second hero of a double volley
        public double AimAt;
        public byte Volleys;
        // Attacks, each with its own warning; they may run together. The Watcher's lines (a fan of 1, 3 or 5) ...
        public Vector3 LineFrom,LineDir,LineDir2;
        public double LineAt;
        public byte Lines,Twin;            // Twin: two lines, each its own way
        // ... the Maw's lunge and bite ...
        public Vector3 LungeFrom,LungeTo,BitePoint;
        public double LungeAt,BiteAt;
        public byte Lunge,Bite;
        // ... and the cuts the Bent draws under the heroes' feet.
        public Vector3 SlashA0,SlashB0,SlashA1,SlashB1;
        public double SlashAt;
        public byte Slashes;
        // Their own attacks, one of each at a time (AnomalyActs).
        public AnomalyMove BentAct,WatcherAct,MawAct;
        // The Watcher sinks into the floor and rises elsewhere.
        public double SinkAt;
        // The bars: linked, the healthiest, the most wounded, those standing on the phase's mark (a bit per anomaly).
        public byte Linked,OpenMask,GuardMask,Floors;

        public Vector3 Side => Vector3.Cross(Vector3.up,Axis);
        public Vector3 A(int i) => i==0 ? A0 : A1;
        public Vector3 B(int i) => i==0 ? B0 : B1;
        public bool IsShown(int i) => (Shown&(1<<i))!=0;
        public bool IsTorn(int i) => (Torn&(1<<i))!=0;
        public bool Whole(int i) => IsShown(i) && !IsTorn(i);
        public bool IsLit(int i) => (Lit&(1<<i))!=0;
        // A seam still stands that no line has set alight.
        public bool Dark { get { for(int i=0;i<Seams;i++) if(Whole(i) && !IsLit(i)) return true;return false; } }
        public bool Busy => Lines!=0 || Lunge!=0 || Bite!=0 || Slashes!=0 || BentAct.On || WatcherAct.On || MawAct.On;
    }

    public static class AnomalyArena
    {
        public static readonly string[] Names={"Delin","Intuetur","Vorat"};
        public static readonly Color[] Colors={new Color(.95f,.9f,.82f),new Color(.62f,.66f,1f),new Color(.45f,.85f,1f)};
        // Model units to metres (the rigs stand .997, 1.193 and .573 units tall).
        public static readonly float[] ModelScale={6.2f,5.0f,6.6f};
        public const float MawHover=1.15f;

        public const float IntroTime=4.6f,TurnTime=3.2f,FinaleTime=1.6f;
        public const float SeamHalf=2.7f,SeamReach=.5f,SeamDamage=10,SeamRest=1.1f;
        public const float CarveWindup=1.05f,CarveDraw=.7f,CarveRest=.45f,CarveHalfWidth=1.35f,CarveDamage=26;
        public const float MarkTime=2.4f,MarkRadius=1.5f,ReturnWarn=.95f,ChargeSpeed=28,ChargeHalf=1.9f,ChargeDamage=34,Overshoot=2.2f,TearRun=5;
        public const float LineWindup=.9f,LineHalf=.5f,LineLength=36,LineDamage=18,LineSpread=17,AimTime=1.7f;
        public const float LungeWindup=.8f,LungeTime=.34f,LungeHalf=1.35f,LungeMax=11,LungeDamage=20;
        public const float BiteWindup=.75f,BiteRadius=3,BiteDamage=22,SlashWindup=.8f,SlashHalf=.85f,SlashReach=3,SlashDamage=18;
        public const float RestTime=2.3f,SinkTime=1.3f;
        // Shares of a hit: covered by a partner, in the Watcher's shadow, from the Maw's side, behind the white edge.
        public const float Covered=.3f,Shadowed=.2f,Barred=.25f,Edged=.15f;

        public static bool Hosts(SectorWorld world,RunFloorState floor) =>
            world && world.Layout!=null && floor.LocalFloor>=TowerRoute.FloorsPerStage && world.RoomBiome(world.Layout.End)==BiomeId.WasteChute;

        public static Vector3 At(in AnomalyState s,float along,float across)
        {
            Vector3 p=s.Center+s.Axis*along+s.Side*across;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        }
        public static float LaneGap(float radius) => Mathf.Min(7.5f,radius*.37f);
        // Half the length of a lane this far from the middle one.
        public static float LaneHalf(in AnomalyState s,float across) => Mathf.Max(6,Mathf.Sqrt(Mathf.Max(1,s.Radius*s.Radius-across*across))-1.2f);

        // The end of the k-th line of the fan: the platform's edge stops it.
        public static Vector3 LineEnd(in AnomalyState s,int k,int count)
        {
            Vector3 d=s.Twin!=0 ? k==0 ? s.LineDir : s.LineDir2 : Quaternion.AngleAxis((k-(count-1)*.5f)*LineSpread,Vector3.up)*s.LineDir;
            return Along(s,s.LineFrom,d);
        }
        public static Vector3 Along(in AnomalyState s,Vector3 from,Vector3 dir)
        {
            Vector3 o=from-s.Center;o.y=0;float b=Vector3.Dot(o,dir),c=o.sqrMagnitude-s.Radius*s.Radius;
            return from+dir*Mathf.Clamp(-b+Mathf.Sqrt(Mathf.Max(0,b*b-c)),2,LineLength);
        }
        public static bool Lights(in AnomalyState s,int i,Vector3 from,Vector3 to) =>
            AnomalyRules.Crosses(from.x,from.z,to.x,to.z,s.A(i).x,s.A(i).z,s.B(i).x,s.B(i).z,.3f);

        public static float RushWarn(in AnomalyState s) => s.Turned!=0 ? ReturnWarn : AnomalyRules.ChargeWarn(s.Phase);
        // Where the Maw is on its charge (0..1 of the way).
        public static float RushProgress(in AnomalyState s,double now)
        {
            float t=Mathf.Clamp01((float)(now-s.RushAt)/Mathf.Max(.05f,s.RushTime));
            return t*t*(1.6f-.6f*t);
        }
        // 0 standing .. 1 under the floor.
        public static float Sunk(in AnomalyState s,double now)
        {
            float t=(float)(now-s.SinkAt)/SinkTime;
            return t<=0 || t>=1 ? 0 : Mathf.SmoothStep(0,1,Mathf.Min(t,1-t)/.42f);
        }

        // Whose weak spot is bare right now (a hit there lands in full); a bit per anomaly.
        public static int Bare(in AnomalyState s)
        {
            int mask=0;
            switch(s.Mode)
            {
                case AnomalyMode.Open: mask=7;break;
                case AnomalyMode.Charge: mask=2|(s.Hand!=0 ? 1 : 0);break;
                case AnomalyMode.Rest: mask=2|4;break;
                case AnomalyMode.Intro: case AnomalyMode.Turn: case AnomalyMode.Finale: return 0;
            }
            return s.Linked!=0 ? (mask|s.OpenMask)&~s.GuardMask : mask;
        }

        // The share of a hit that reaches an anomaly. from: where the attacker stands.
        public static float Share(in AnomalyState s,int kind,Vector3 body,Vector3 watcher,Vector3 maw,Vector3? from,double now)
        {
            if(s.Mode==AnomalyMode.Intro || s.Mode==AnomalyMode.Turn || s.Mode==AnomalyMode.Finale) return 0;
            if(kind==(int)AnomalyKind.Maw && AnomalyActs.Under(s.MawAct,now)>.5f) return 0;
            float share=Covered;
            if(s.Mode==AnomalyMode.Open || s.Linked!=0 && (s.OpenMask&(1<<kind))!=0) share=1;
            else switch((AnomalyKind)kind)
            {
                case AnomalyKind.Bent: share=s.Hand==0 ? Covered : s.Mode==AnomalyMode.Charge ? 1 : Shadowed;break;
                case AnomalyKind.Watcher:
                    if(s.Mode==AnomalyMode.Rest) share=1;
                    else if(s.Mode==AnomalyMode.Charge)
                    {
                        share=1;
                        if(now<s.RushAt && from.HasValue)
                        {
                            Vector3 a=maw-watcher,b=from.Value-watcher;a.y=b.y=0;
                            if(Vector3.Angle(a,b)<55) share=Barred;
                        }
                    }
                    break;
                case AnomalyKind.Maw:
                    if(s.Mode!=AnomalyMode.Rest) break;
                    share=1;
                    if(from.HasValue)
                        for(int i=0;i<s.Seams;i++)
                            if(s.Whole(i) && AnomalyRules.Crosses(from.Value.x,from.Value.z,body.x,body.z,s.A(i).x,s.A(i).z,s.B(i).x,s.B(i).z,.1f)) share=Edged;
                    break;
            }
            if(s.Linked!=0 && (s.GuardMask&(1<<kind))!=0) share*=AnomalyRules.GuardShare;
            return share;
        }
    }
}
