using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Cibarius, the God of Blight: the boss at the end of the last mycelium floor of a stage.
    // He walks the arena after the heroes and strikes with his limbs (each stomp is marked on the floor first).
    // Every lost quarter of his health he walks back to his mark and runs the ring puzzle there, calling fauna of
    // his biome to get in the way: three root supports, a mycelium strip from each across the arena and a large
    // reflector at the end of each strip. He stomps a foot toward the reflector to stand on and sends a wave out
    // in every direction; a hero on that reflector when the wave arrives sends it back along the strip into the
    // support, which stuns him: the bell comes down to melee height and takes extra damage. Anyone else the front
    // crosses is hit unless they jump it. A missed wave leaves spores on that sector. Two misses in a row enrage
    // him: he walks off his mark and fights faster and harder for a while before he tries the puzzle again.
    //   At 75%: one stomp, one wave.
    //   At 50%: a series of two stomps, marked by one and two notches; both waves must come back.
    //   At 25%: spores burst into two sectors, the wave of the third must come back; it clears a path and splits
    //     the bell, which falls on its side near the floor. Then he fights on foot to the end.
    // His special attacks on foot: spore mortars at a far hero, a line of erupting roots toward one at
    // middle range, the bell's toll (a jumpable ring) around him when they crowd him.
    public enum CibariusCast : byte { None, Mortar, Roots, Toll }
    public enum CibariusMode : byte { Rest, Ring, Sag, Window, Rise, Roam, Gather }

    public struct CibariusState : INetworkSerializeByMemcpy
    {
        public byte Phase;
        public CibariusMode Mode;
        // Sectors of the current series: First rings at StrikeFirst; Second (phase 2 only, else NoSector) at StrikeSecond.
        public byte First,Second;
        // Phase 1: supports still glowing in this cycle (bit per sector).
        public byte Lit;
        // Waves of the current series that came back / were missed (bit per sector).
        public byte Returned,Missed;
        // Phase 3 window: the bell is split and lies on its side.
        public byte Cracked;
        // Counts series, so clients notice a new one.
        public byte Serial;
        // The sector the bell hangs over in a window (phase 3: its path) and between which supports (phases 1-2).
        public byte WindowSector;
        // Phase 3: the support that drags.
        public byte DragLeg;
        public double ModeAt,StrikeFirst,StrikeSecond;
        public double Spore0,Spore1,Spore2;
        public byte PathSector;
        public double PathAt;
        // Misses in a row of the current puzzle, and whether he is enraged (until the next solved puzzle).
        public byte Mistakes,Rage;
        public double RageUntil;
        // His mark: where the arena lies and which way it faces.
        public Vector3 Home;
        public float HomeYaw;
        // The current limb strike: which support's foot, from when, landing when and where.
        public byte LimbLeg;
        public double LimbFrom,LimbAt;
        public Vector3 LimbPoint;
        // The current special attack (CibariusCast) and when its windup ends; clients pose it.
        public byte Cast;
        public double CastFrom,CastAt;
        public Vector3 CastPoint;

        public const byte NoSector=255;
        public double SporeAt(int sector) => sector==0 ? Spore0 : sector==1 ? Spore1 : Spore2;
        public void SetSpore(int sector,double at) { if(sector==0) Spore0=at; else if(sector==1) Spore1=at; else Spore2=at; }
        public bool Has(byte mask,int sector) => (mask&(1<<sector))!=0;
    }

    public static class CibariusArena
    {
        public const string Id="cibarius";
        // Model units to metres: the idol stands about 7.5 m tall.
        public const float ModelScale=8;
        public const float ReflectorRadius=12.5f,ReflectorReach=3.4f,StripWidth=2.4f,SectorHalfAngle=60;
        public const float WaveStart=2.4f,WaveSpeed=10,WaveBand=1.5f,ReturnSpeed=16;
        public const float SporeInner=2.2f,SporeOuter=ReflectorRadius-1.3f,SporeFull=6,SporeGone=16,PathHalfWidth=2.2f;
        public const float WaveDamage=17,SporeTick=.5f,SporeDamage=2.5f,BurstDamage=10;
        public const float Windup1=2.4f,Windup2=2.6f,Windup3=2.8f,Recovery=1.1f;
        public const float SagTime=1.1f,WindowTime=6,CrackedWindowTime=7,RiseTime=1.7f;
        // A reflector stays cocked this long after the hero steps off it.
        public const float ArmHold=.6f;
        // Phase 2: a plain run from one reflector to the next, plus a margin.
        public static float SeriesInterval => 2*ReflectorRadius*Mathf.Sin(SectorHalfAngle*Mathf.Deg2Rad)/RunSpeed+.45f;
        static float RunSpeed => AstralSession.Instance && AstralSession.Instance.Catalog ? AstralSession.Instance.Catalog.MoveSpeed : 7;
        public static float WaveTravel => (ReflectorRadius-WaveStart)/WaveSpeed;
        public static float ReturnTravel => (ReflectorRadius-FootRadius)/ReturnSpeed;
        public const float Phase2At=.6f,Phase3At=.15f;
        // A ring puzzle every quarter of his health: at 75%, 50% and 25%.
        public const int Puzzles=3;
        public const float PuzzleStep=.25f;
        public static float Threshold(int puzzle) => 1-PuzzleStep*Mathf.Clamp(puzzle,0,Puzzles);
        // On foot: walking, the limb strikes, and the rage after two missed waves.
        public const float WalkSpeed=1.9f,RageWalkSpeed=3.4f,GatherSpeed=5.5f;
        public const float LimbReach=6.5f,LimbRadius=2.8f,RageLimbRadius=3.4f,LimbDamage=15,RageLimbDamage=21;
        public const float LimbWindup=1.1f,RageLimbWindup=.72f,LimbRest=2.6f,RageLimbRest=1.15f;
        public const float RageTime=11,WindowBonus=1.35f;
        public const float MortarWindup=.95f,RootsWindup=.75f,TollWindup=.85f,SpecialRest=4.2f,RageSpecialRest=2.4f;
        // Window bell: centre height and distance from the trunk axis.
        public const float BellLowHeight=1.25f,BellLowRadius=1.9f,BellCrackedRadius=3.5f,BellCrackedHeight=.75f,BellRadius=.95f;
        // Where the health bar and generic targeting look: the trunk under the cap.
        public const float BodyHeight=5.4f;

        // Feet directions in model space (+Z = the bell side), from Resources/Cibarius/Cibarius.rig.json.
        static Vector3[] feet;
        static float footRadius;
        public static float FootRadius { get { Load();return footRadius; } }

        static void Load()
        {
            if(feet!=null) return;
            feet=new Vector3[3];
            var json=Resources.Load<TextAsset>("Cibarius/Cibarius.rig");
            var data=json ? JsonUtility.FromJson<RigFeet>(json.text) : null;
            float total=0;
            for(int i=0;i<3;i++)
            {
                // Blender (x, y, z) to Unity (-x, z, -y): the FBX export keeps -Y as the front.
                Vector3 f=data!=null && data.feet!=null && data.feet.Length==3 ? new Vector3(-data.feet[i].x,0,-data.feet[i].y) :
                    Quaternion.Euler(0,-90+i*120,0)*Vector3.forward*.33f;
                feet[i]=f*ModelScale;total+=feet[i].magnitude;
            }
            footRadius=total/3;
        }
        [System.Serializable] sealed class RigFeet { public Vector3[] feet; }

        // Unit direction of sector i (its support, strip and reflector) in the world.
        public static Vector3 Direction(Transform boss,int sector)
        {
            Load();
            Vector3 d=boss.rotation*feet[sector];d.y=0;
            return d.sqrMagnitude>1e-6f ? d.normalized : Vector3.forward;
        }
        public static Vector3 Foot(Transform boss,int sector) { Load();return boss.position+boss.rotation*feet[sector]; }
        public static Vector3 Reflector(Transform boss,int sector)
        {
            var p=boss.position+Direction(boss,sector)*ReflectorRadius;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        }
        // The other sector's direction is the gap between two supports.
        public static Vector3 Gap(Transform boss,int a,int b)
        {
            Vector3 d=Direction(boss,a)+Direction(boss,b);
            return d.sqrMagnitude>1e-4f ? d.normalized : Direction(boss,a);
        }
        public static int SectorOf(Transform boss,Vector3 point,out float radius)
        {
            Vector3 d=point-boss.position;d.y=0;radius=d.magnitude;
            int best=0;float dot=-2;
            for(int i=0;i<3;i++) { float k=Vector3.Dot(d.normalized,Direction(boss,i));if(k>dot) { dot=k;best=i; } }
            return best;
        }
        // Distance across the strip of a sector (its mycelium path) from the strip's centre line.
        public static float PathOffset(Transform boss,int sector,Vector3 point)
        {
            Vector3 d=point-boss.position;d.y=0;
            Vector3 dir=Direction(boss,sector);
            return Vector3.Dot(d,dir)<0 ? float.MaxValue : Vector3.Cross(dir,d).magnitude;
        }
        public static float SporeLevel(in CibariusState s,int sector,double now)
        {
            double at=s.SporeAt(sector);
            if(at<=0 || now<at) return 0;
            float age=(float)(now-at);
            return age<SporeFull ? Mathf.Clamp01(age/.6f) : 1-Mathf.Clamp01((age-SporeFull)/(SporeGone-SporeFull));
        }
        // Phase 3: the returned wave cleared this strip of the spores that were there before it.
        public static bool PathClear(in CibariusState s,int sector,double now) =>
            s.PathSector==sector && s.PathAt>0 && now>=s.PathAt && s.SporeAt(sector)<=s.PathAt;
        public static float Arrival(double strike) => (float)strike+WaveTravel;

        // The boss stands at the end of the last floor of a mycelium stage.
        public static bool Hosts(SectorWorld world,RunFloorState floor) =>
            world && world.Layout!=null && floor.LocalFloor>=TowerRoute.FloorsPerStage && world.RoomBiome(world.Layout.End)==BiomeId.Mycelium;
    }
}
