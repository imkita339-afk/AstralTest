using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // One running attack of Cibarius. Everything a client needs to draw it is here, so a warning on the floor is exactly
    // what the server strikes. Up to four run at a time (CibariusMoves): what an attack leaves behind outlives it.
    public struct CibariusMove
    {
        public CibariusAct Kind;
        public byte Count;         // strikes, bombs, lines, rings, swings, beats, shelters, threads
        public byte Aims;          // heroes it is aimed at
        public sbyte Side;         // the way the bell swings, the first gills, the rhythm of the rings
        public float Warn,Step;    // seconds of warning before At; seconds between strikes
        public float Hurt;         // damage factor
        public double At;          // the first strike
        public Vector3 From;       // where it comes from or lies
        public float Turn;         // its own turn, degrees; the rings' reach
        public Vector3 P0,P1,P2,P3;   // aimed points; y is CibariusActs.Unset until they are aimed
        public uint H0,H1,H2,H3;      // the heroes a thread ties, two by two

        public bool On => Kind!=CibariusAct.None;
        public Vector3 Point(int i) => i==0 ? P0 : i==1 ? P1 : i==2 ? P2 : P3;
        public void SetPoint(int i,Vector3 p) { if(i==0) P0=p;else if(i==1) P1=p;else if(i==2) P2=p;else P3=p; }
        public bool Aimed(int i) => Point(i).y>CibariusActs.Unset+1;
        public uint Hero(int i) => i==0 ? H0 : i==1 ? H1 : i==2 ? H2 : H3;
        public void SetHero(int i,uint id) { if(i==0) H0=id;else if(i==1) H1=id;else if(i==2) H2=id;else H3=id; }
    }
    public struct CibariusMoves : INetworkSerializeByMemcpy
    {
        public const int Slots=4;
        public CibariusMove A,B,C,D;
        public CibariusMove this[int i]
        {
            readonly get => i==0 ? A : i==1 ? B : i==2 ? C : D;
            set { if(i==0) A=value;else if(i==1) B=value;else if(i==2) C=value;else D=value; }
        }
    }

    public static class CibariusActs
    {
        public const float Unset=-1000;
        public const float StompRadius=2.45f,StompDamage=19,StompReach=7.5f;
        public const float BombStep=.09f,BombFlight=1.25f,BombRadius=1.9f,BombDamage=14,CloudRadius=2,CloudTime=3.2f,CloudTick=.55f,CloudDamage=3,BombHeight=6;
        public const float RootLength=15,RootSpeed=24,RootHalf=.95f,RootDamage=18,ThornTime=2,ThornHalf=.7f,ThornDamage=8,ThornTop=.9f;
        public const float RingSpeed=11,RingReach=13,RingHalf=.55f,RingDamage=15,RingTop=.5f;
        public const float SwingTime=1.3f,SwingSweep=345,SwingIn=3.3f,SwingOut=9.2f,SwingHalf=1.25f,SwingDamage=26,SwingPause=.3f;
        public const int Gills=8;public const float GillReach=13.5f,GillDamage=20,GillSlack=.22f,GillBurst=.35f;
        public const float ShelterRing=7.5f,ShelterRadius=2,ShadeReach=19,ShadeDamage=30,ShadeRain=1.1f;
        public const float BondBreak=8.5f,BondDamage=24;
        public const float LeapCrouch=.8f,LeapLock=.72f,LeapSpeed=11.5f,LeapHeight=10,LeapRadius=4.1f,LeapDamage=30,LeapRun=12,LeapRing=14,LeapRunTime=1.15f;

        // Seconds of warning before the first strike (times the phase's pace), between strikes, and how long the last
        // strike holds him in place.
        public static float Warn(CibariusAct act) => act switch
        {
            CibariusAct.Stomp => 1,CibariusAct.Mortar => .95f,CibariusAct.Roots => 1.05f,CibariusAct.Toll => 1.05f,CibariusAct.Swing => 1.25f,
            CibariusAct.Gills => 1.3f,CibariusAct.Shade => 3.3f,CibariusAct.Bond => 2.7f,_ => 2.6f
        };
        public static float Step(CibariusAct act) => act switch
        {
            CibariusAct.Stomp => .86f,CibariusAct.Toll => .95f,CibariusAct.Gills => 1.02f,CibariusAct.Mortar => BombStep,CibariusAct.Swing => SwingTime+SwingPause,_ => 0
        };
        public static float Rests(CibariusAct act) => act switch
        {
            CibariusAct.Stomp => .45f,CibariusAct.Mortar => .3f,CibariusAct.Roots => .5f,CibariusAct.Toll => .35f,CibariusAct.Swing => SwingTime+.85f,
            CibariusAct.Gills => .5f,CibariusAct.Shade => ShadeRain+.3f,CibariusAct.Bond => .5f,_ => 1.2f
        };
        static float After(CibariusAct act) => act switch
        {
            CibariusAct.Stomp => .25f,CibariusAct.Mortar => BombFlight+CloudTime,CibariusAct.Roots => RootLength/RootSpeed+ThornTime,CibariusAct.Toll => RingReach/RingSpeed,
            CibariusAct.Swing => SwingTime,CibariusAct.Gills => GillBurst,CibariusAct.Shade => ShadeRain,CibariusAct.Bond => .35f,_ => LeapRunTime
        };
        // The rings keep a rhythm: with Side 1 the second one is late.
        public static double StrikeAt(in CibariusMove m,int k) => m.At+k*m.Step+(m.Kind==CibariusAct.Toll && m.Side>0 && k>0 ? m.Step*.45f : 0);
        static int Strikes(in CibariusMove m) => m.Step>0 ? Mathf.Max(1,m.Count) : 1;
        public static double Ends(in CibariusMove m) => StrikeAt(m,Strikes(m)-1)+After(m.Kind);
        // Until when he is busy with it.
        public static double Busy(in CibariusMove m) => StrikeAt(m,Strikes(m)-1)+Rests(m.Kind);
        public static float Warned(in CibariusMove m,double now) => Mathf.Clamp01(1-(float)(m.At-now)/Mathf.Max(.05f,m.Warn));
        // 0..1 of the warning of strike k.
        public static float Warned(in CibariusMove m,int k,double now) => Mathf.Clamp01(1-(float)(StrikeAt(m,k)-now)/Lead(m,k));
        // How long strike k is marked on the floor before it lands.
        public static float Lead(in CibariusMove m,int k) => k==0 ? Mathf.Max(.05f,Mathf.Min(m.Warn,m.Kind==CibariusAct.Stomp ? .9f : 9)) : m.Kind==CibariusAct.Stomp ? .84f : Mathf.Max(.05f,m.Step);

        public static Vector3 Ahead(float yaw) => Quaternion.AngleAxis(yaw,Vector3.up)*Vector3.forward;
        // The root lines stop following their targets this long before they strike.
        public static float RootLock(in CibariusMove m) => Mathf.Min(.88f,m.Warn-.02f);
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }

        // ------------------------------------------------------------------ shapes
        public static double BombAt(in CibariusMove m,int i) => m.At+i*m.Step;
        // The first bomb of a hero falls on them, the others around.
        public static Vector3 Bomb(in CibariusMove m,int i)
        {
            int aims=Mathf.Max(1,m.Aims),n=i/aims;
            float a=(m.Turn+i*137.5f)*Mathf.Deg2Rad,r=n==0 ? 0 : 2.3f+n*.75f;
            return m.Point(i%aims)+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
        }
        public static Vector3 BombPath(in CibariusMove m,int i,double now)
        {
            float t=Mathf.Clamp01((float)(now-BombAt(m,i))/BombFlight);
            return Vector3.Lerp(m.From+Vector3.up*6.4f,Bomb(m,i),t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*BombHeight);
        }
        public static Vector3 Line(in CibariusMove m,int i) { Vector3 d=Flat(m.Point(i)-m.From);return d.sqrMagnitude>.01f ? d.normalized : Ahead(m.Turn); }
        public static float RootFront(in CibariusMove m,double now) => Mathf.Min(RootLength,(float)(now-m.At)*RootSpeed);
        public static float RingFront(in CibariusMove m,int k,double now) => (float)(now-StrikeAt(m,k))*RingSpeed;

        // Where the swung bell is: it starts behind him, so it reaches its target half way round.
        public static float SwingYaw(in CibariusMove m,int k,double now)
        {
            float t=Mathf.Clamp01((float)(now-StrikeAt(m,k))/SwingTime);t=t*t*(3-2*t)*.35f+t*.65f;
            float side=(k&1)==0 ? m.Side : -m.Side;
            return m.Turn+180+side*(t*SwingSweep+(360-SwingSweep)*.5f);
        }
        // Which swing it is now, -1 between and before them.
        public static int SwingOf(in CibariusMove m,double now)
        {
            for(int k=0;k<m.Count;k++) if(now>=StrikeAt(m,k) && now<StrikeAt(m,k)+SwingTime) return k;
            return -1;
        }

        public static bool InGill(in CibariusMove m,int beat,Vector3 at)
        {
            Vector3 d=Flat(at-m.From);float far=d.magnitude;
            if(far>GillReach) return false;
            float wide=360f/Gills,a=Mathf.Repeat(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg-m.Turn,360)/wide;
            int gill=Mathf.FloorToInt(a);
            if(((gill+beat+m.Side)&1)!=0) return false;
            // Standing on the line counts as having left.
            float edge=Mathf.Min(a-gill,gill+1-a)*wide*Mathf.Deg2Rad*far;
            return edge>GillSlack;
        }

        public static Vector3 Shelter(in CibariusMove m,int i) => m.From+Ahead(m.Turn+i*360f/Mathf.Max(1,m.Count))*ShelterRing;

        // His leap: how high he is, 0 on the ground.
        public static float Height(in CibariusMove m,double now)
        {
            if(m.Kind!=CibariusAct.Leap) return 0;
            double up=m.At-m.Warn+LeapCrouch;
            if(now<=up || now>=m.At) return 0;
            float u=(float)((now-up)/(m.At-up));
            return LeapHeight*(1-Mathf.Pow(Mathf.Abs(2*u-1),2.6f));
        }
        public static float Height(in CibariusMoves all,double now)
        {
            float h=0;for(int i=0;i<CibariusMoves.Slots;i++) h=Mathf.Max(h,Height(all[i],now));
            return h;
        }
    }
}
