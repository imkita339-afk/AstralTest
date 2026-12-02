using System;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Karax, the Orbit Devourer: a giant stone crab at the end of the last floor of a star cemetery stage. A cosmic
    // core glows in the cracks of his shell. Eight planets of the solar system orbit over his arena (the four inner
    // ones on a near ring, the four giants on a far one) and each casts a moving light projection on the floor that
    // carries one of three runes: comet, ring, spiral (abyss). Every planet sings one note, do to the high do.
    //
    // Each quarter of his health is a phase. While he paces the arena's edge (sideways, like a crab) and now and then
    // sends a slow wall of force across it with a claw, minions come in waves: hounds (comet particles), shield
    // bearers (ring) and crystal bearers (abyss). Each drops three particles; five of one rune make an activator.
    // After the first kill of a phase the planets of the melody flash and sing in order, and keep repeating it.
    // An activator of the right rune brought into the projection of the next planet of the melody lights it; a
    // wrong one makes the projection lash out. With the last planet lit he opens a window: three times he turns to
    // a hero and raises a claw (a strip on the floor shows the path), dashes, brakes on the claw and sinks onto his
    // front legs with his shell open low on both sides; the core takes damage there. A dash through a lit planet's
    // projection (once per window) makes that planet pulse and the next opening lasts longer. In the last phase
    // beams run between projections during the swing and the dash. A quarter gone ends the phase; three attacks
    // without it send the heroes back to the same melody.
    public enum KaraxMode : byte { Gather, Rally, Swing, Dash, Exposed, Recover, Closing }
    public enum KaraxEvent : byte { Pickup, Lit, Wrong, Scatter, Pulse, Phase, Retry, Window, Reveal, Activator }

    public struct KaraxState : INetworkSerializeByMemcpy
    {
        public byte Phase;              // 1..4 (0 before the first tick)
        public KaraxMode Mode;
        public double ModeAt;
        public int Seed;
        public uint Order;              // the melody: planet per step, 3 bits each
        public ushort Runes;            // rune per planet, 2 bits each
        public byte Count,Lit;          // planets in the melody; how many of them are lit
        public byte Revealed;           // the melody has been shown this phase
        public byte Attempt;            // melodies of this phase sent back
        public double MelodyAt;         // first note of the melody's playback; it repeats every MelodyPeriod
        public Vector3 Center;          // the arena: centre, radius of the floor, his walking ring
        public float Radius,WalkRadius,Spin;
        // A slow wall of force sent across the floor by a claw: windup ends at WaveAt, then it travels along WaveDir.
        public double WaveAt;
        public Vector3 WaveFrom,WaveDir;
        public float WaveHalf,WaveRange;
        // A claw snap at a hero standing at his feet.
        public double SnapFrom,SnapAt;
        public Vector3 SnapPoint;
        // The window: the attack of the series (0..2), the dash and the opening.
        public byte Series;
        public byte Pulse;              // 0 unused, 1 armed (the next opening is longer), 2 spent this window
        public byte PulsePlanet;
        public Vector3 DashFrom,DashTo;
        public double DashAt,ExposedUntil;
        // Last phase: beams between projections (pairs packed 3+3 bits), shown from BeamsFrom, live from BeamsAt.
        public uint Beams;
        public byte BeamCount;
        public double BeamsFrom,BeamsAt,BeamsUntil;

        public int Planet(int step) => KaraxRules.OrderAt(Order,step);
        public KaraxRune Rune(int planet) => KaraxRules.RuneAt(Runes,planet);
        public int Step(int planet) => KaraxRules.StepOf(Order,Count,planet);
        public bool IsLit(int planet) { int step=Step(planet);return step>=0 && step<Lit; }
        public int NextPlanet => Lit<Count ? Planet(Lit) : -1;
        public bool Window => Mode==KaraxMode.Rally || Mode==KaraxMode.Swing || Mode==KaraxMode.Dash || Mode==KaraxMode.Exposed || Mode==KaraxMode.Recover;
        public void Beam(int i,out int a,out int b) { a=(int)((Beams>>(i*6))&7);b=(int)((Beams>>(i*6+3))&7); }
    }

    // A particle on the floor, flying to it, being drawn into a crystal, or held inside one.
    public struct KaraxMote : INetworkSerializeByMemcpy, IEquatable<KaraxMote>
    {
        public const byte Loose=0,Drawn=1,Held=2;
        public ushort Id;
        public KaraxRune Rune;
        public byte State;
        public Vector3 From,To;
        public double At;
        public ulong Holder;
        public bool Equals(KaraxMote o) => Id==o.Id && Rune==o.Rune && State==o.State && From==o.From && To==o.To && At==o.At && Holder==o.Holder;
        public override bool Equals(object o) => o is KaraxMote m && Equals(m);
        public override int GetHashCode() => Id;
    }

    public static class KaraxArena
    {
        public const string Id="karax";
        // Model units to metres: the dome is about 6.5 m across, the claws reach 5.5 m from the centre.
        public const float ModelScale=10;
        public const float ShellRadius=3.1f,BodyHeight=2.1f,FlankOffset=2.85f,FlankHeight=1.15f,FlankRadius=1.45f;
        // The planets and their projections.
        public const float ProjectionRadius=1.9f,PlanetHeight=7.2f,NoteGap=.62f,MelodyRest=4.6f;
        public static float MelodyPeriod(int count) => count*NoteGap+MelodyRest;
        public static readonly string[] PlanetNames={"Меркурий","Венера","Земля","Марс","Юпитер","Сатурн","Уран","Нептун"};
        public static readonly Color[] PlanetColors={
            new Color(.72f,.68f,.66f),new Color(.95f,.82f,.52f),new Color(.36f,.62f,.98f),new Color(.95f,.42f,.26f),
            new Color(.9f,.72f,.52f),new Color(.95f,.86f,.6f),new Color(.55f,.9f,.95f),new Color(.3f,.45f,1f)};
        public static readonly float[] PlanetSizes={.5f,.75f,.8f,.6f,1.55f,1.3f,1f,1f};
        public static readonly string[] RuneNames={"","Кометы","Кольца","Бездны"};
        public static readonly string[] RuneTitles={"","Комета","Кольцо","Бездна"};
        public static readonly Color[] RuneColors={Color.white,new Color(.42f,.86f,1f),new Color(1f,.78f,.32f),new Color(.74f,.4f,1f)};

        // Walking, the claw wave, the snap.
        public const float WalkSpeed=1.9f,ClosingSpeed=5,WaveWindup=1.45f,WaveSpeed=4.2f,WaveThickness=1.2f,WaveHeight=3.3f,WaveDamage=16;
        public const float SnapReach=4.6f,SnapRadius=2.3f,SnapWindup=.8f,SnapDamage=16,SnapRest=2.8f;
        // The window.
        public const float RallyTime=1.7f,SwingTime=1.55f,LastSwingTime=1.35f,DashTime=.62f,BrakeTime=.5f;
        public const float ExposedTime=4.6f,PulseBonus=2.2f,RecoverTime=1.1f,DashMax=11,DashMin=4,DashHalfWidth=3.1f,DashDamage=24;
        public const float ExposedBonus=1.25f;
        public const float BeamWarn=.9f,BeamWidth=.75f,BeamDamage=14;
        // Particles.
        public const float MoteFlight=.55f,MoteReach=1.15f,CrystalPull=4.6f,DrawTime=.8f;
        public const int MaxMotes=72;
        public const float WrongWaveRadius=3.8f,WrongDamage=9;

        public static bool Hosts(SectorWorld world,RunFloorState floor) =>
            world && world.Layout!=null && floor.LocalFloor>=TowerRoute.FloorsPerStage && world.RoomBiome(world.Layout.End)==BiomeId.StarCemetery;

        // ------------------------------------------------------------------ planets
        // The four inner planets ride a near ring, the four giants a far one; inner ones move faster.
        public static float OrbitRadius(in KaraxState s,int planet)
        {
            float outer=Mathf.Max(6.5f,s.WalkRadius-5.2f);
            float r=planet<4 ? outer*.5f : outer;
            return r+.45f*Mathf.Sin(planet*1.7f+s.Spin);
        }
        static float OrbitSpeed(int planet) => planet<4 ? .15f : -.075f;
        public static float OrbitAngle(in KaraxState s,int planet,double now) =>
            s.Spin+(planet%4)*Mathf.PI*.5f+(planet<4 ? 0 : Mathf.PI*.25f)+(float)(now%10000.0)*OrbitSpeed(planet);
        public static Vector3 Projection(in KaraxState s,int planet,double now)
        {
            float a=OrbitAngle(s,planet,now),r=OrbitRadius(s,planet);
            Vector3 p=s.Center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        }
        public static Vector3 Planet(in KaraxState s,int planet,double now)
        {
            float a=OrbitAngle(s,planet,now),r=OrbitRadius(s,planet);
            float bob=Mathf.Sin((float)(now%1000.0)*.8f+planet*1.3f)*.25f;
            return s.Center+new Vector3(Mathf.Cos(a)*r,PlanetHeight+(planet>=4 ? 1.2f : 0)+bob,Mathf.Sin(a)*r);
        }
        // The planet whose projection holds this point (the nearest one), or -1.
        public static int ProjectionAt(in KaraxState s,Vector3 point,double now,float margin=0)
        {
            int best=-1;float bestDistance=float.MaxValue;
            for(int i=0;i<KaraxRules.Planets;i++)
            {
                Vector3 d=point-Projection(s,i,now);
                if(Mathf.Abs(d.y)>3) continue;
                d.y=0;float m=d.magnitude;
                if(m<=ProjectionRadius+margin && m<bestDistance) { bestDistance=m;best=i; }
            }
            return best;
        }
        // Flashing of a planet by the melody playback: 1 at its note, fading over a beat; -1 before the reveal.
        public static float Flash(in KaraxState s,int planet,double now,out bool sounding,out double noteAt)
        {
            sounding=false;noteAt=-1;
            int step=s.Step(planet);
            if(step<0 || s.Revealed==0 || s.Mode!=KaraxMode.Gather || now<s.MelodyAt) return 0;
            float period=MelodyPeriod(s.Count);
            double since=now-s.MelodyAt;
            double cycle=Math.Floor(since/period);
            noteAt=s.MelodyAt+cycle*period+step*NoteGap;
            float age=(float)(now-noteAt);
            if(age<0) return 0;
            sounding=age<.08f;
            return Mathf.Exp(-age*2.6f);
        }

        // ------------------------------------------------------------------ his body
        public static Vector3 Flank(Transform boss,int side) =>
            boss.position+boss.right*(side<0 ? -FlankOffset : FlankOffset)+Vector3.up*FlankHeight+boss.forward*.25f;
        public static float DashProgress(in KaraxState s,double now) => Mathf.Clamp01((float)(now-s.DashAt)/DashTime);
        public static Vector3 DashPoint(in KaraxState s,float t)
        {
            float e=t*t*(3-2*t);
            return Vector3.Lerp(s.DashFrom,s.DashTo,e);
        }
        public static float SwingLength(int phase) => phase>=4 ? LastSwingTime : SwingTime;

        // Beam i of the last phase: the segment between two projections, at this moment.
        public static bool BeamSegment(in KaraxState s,int i,double now,out Vector3 a,out Vector3 b)
        {
            a=b=default;
            if(i>=s.BeamCount) return false;
            s.Beam(i,out int pa,out int pb);
            a=Projection(s,pa,now);b=Projection(s,pb,now);
            return true;
        }
        public static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
        {
            p.y=a.y=b.y=0;Vector3 ab=b-a;
            float t=Mathf.Clamp01(Vector3.Dot(p-a,ab)/Mathf.Max(1e-4f,ab.sqrMagnitude));
            return Vector3.Distance(p,a+ab*t);
        }

        public static Vector3 MotePosition(in KaraxMote m,double now)
        {
            float flight=m.State==KaraxMote.Drawn ? DrawTime : MoteFlight;
            float t=Mathf.Clamp01((float)(now-m.At)/flight);
            Vector3 p=Vector3.Lerp(m.From,m.To,m.State==KaraxMote.Drawn ? t*t : t);
            p.y+=Mathf.Sin(t*Mathf.PI)*(m.State==KaraxMote.Drawn ? .6f : 1.2f);
            return p;
        }

        public static EnemyArchetype MinionOf(KaraxRune rune) => rune==KaraxRune.Comet ? EnemyArchetype.KaraxHound :
            rune==KaraxRune.Ring ? EnemyArchetype.KaraxShield : EnemyArchetype.KaraxCrystalbearer;
        public static KaraxRune RuneOf(EnemyArchetype kind) => kind==EnemyArchetype.KaraxHound ? KaraxRune.Comet :
            kind==EnemyArchetype.KaraxShield ? KaraxRune.Ring : kind==EnemyArchetype.KaraxCrystalbearer ? KaraxRune.Abyss : KaraxRune.None;
    }
}
