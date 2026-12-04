using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Cibarius, the God of Blight: the boss at the end of the last mycelium floor of a stage.
    // On foot he walks after the heroes and fights with chains of nine attacks (CibariusRules, CibariusActs).
    // Every lost quarter of his health he walks back to his mark and runs the ring puzzle there, calling fauna of
    // his biome to get in the way: three root supports, a mycelium strip from each across the arena and a large
    // reflector at the end of each strip. He stomps a foot toward the first reflector and sends a wave out in every
    // direction; anyone the front crosses is hit unless they jump it or stand on that reflector. Caught there, the wave
    // does not go home: it runs along the rim to the next reflector, where it must be caught again, and only from the
    // last one back along the strip into the support, which stuns him: the bell comes down to melee height.
    //   Alone, the hero outruns the wave. In a group it is faster and burns whoever sent it on, so the next reflector
    //   needs another hero (CibariusRules.HopTime, MaySend). A hero who falls on the way slows it down.
    //   At 75%: two reflectors. At 50%: all three, and he stamps a ring out to jump on the run. At 25%: all three while
    //   spores fill two sectors (the rim stays clean); the wave clears a path to the trunk and splits the bell.
    // A missed wave leaves spores on that sector. Two misses in a row enrage him: he walks off his mark and fights
    // faster and harder for a while before he tries again.
    public enum CibariusMode : byte { Rest, Ring, Sag, Window, Rise, Roam, Gather }

    public struct CibariusState : INetworkSerializeByMemcpy
    {
        public byte Phase;
        public CibariusMode Mode;
        // The reflectors of the current series in order (NoSector: not used).
        public byte First,Second,Third;
        // Where the wave is: 0 on its way out to First, 1 and 2 along the rim to Second and Third, Homeward back into the support.
        public byte Hop;
        // Reflectors of the series that sent the wave on / where it was lost (bit per sector).
        public byte Returned,Missed;
        // Phase 3 window: the bell is split and lies on its side.
        public byte Cracked;
        // Counts series, so clients notice a new one.
        public byte Serial;
        // The sector the bell hangs over in a window (phase 3: its path) and between which supports (phases 1-2).
        public byte WindowSector;
        // Phase 3: the support that drags.
        public byte DragLeg;
        // Heroes standing when the wave was last sent on, and who sent it.
        public byte Team;
        public uint Sender;
        public double ModeAt,StrikeFirst;
        // The wave on the rim (or going home): when it left and when it arrives.
        public double HopFrom,HopDue;
        public double Spore0,Spore1,Spore2;
        public byte PathSector;
        public double PathAt;
        // Misses in a row of the current puzzle, and whether he is enraged (until the next solved puzzle).
        public byte Mistakes,Rage;
        public double RageUntil;
        // His mark: where the arena lies and which way it faces.
        public Vector3 Home;
        public float HomeYaw;

        public const byte NoSector=255,Homeward=9;
        public readonly int Order(int sector) => sector==First ? 0 : sector==Second ? 1 : sector==Third ? 2 : -1;
        public readonly int Sector(int order) => order==0 ? First : order==1 ? Second : Third;
        public readonly double SporeAt(int sector) => sector==0 ? Spore0 : sector==1 ? Spore1 : Spore2;
        public void SetSpore(int sector,double at) { if(sector==0) Spore0=at; else if(sector==1) Spore1=at; else Spore2=at; }
        public readonly bool Has(byte mask,int sector) => sector<3 && (mask&(1<<sector))!=0;
    }

    public static class CibariusArena
    {
        public const string Id="cibarius";
        // Model units to metres: the idol stands about 7.5 m tall.
        public const float ModelScale=8;
        public const float ReflectorRadius=CibariusRules.Rim,ReflectorReach=CibariusRules.Reach,StripWidth=2.4f,SectorHalfAngle=60;
        public const float WaveStart=2.4f,WaveSpeed=11,WaveBand=1.5f,ReturnSpeed=16;
        public const float SporeInner=2.2f,SporeOuter=ReflectorRadius-1.3f,SporeFull=7,SporeGone=17,PathHalfWidth=2.2f;
        public const float WaveDamage=20,SporeTick=.5f,SporeDamage=3,BurstDamage=12;
        public const float Windup1=2.2f,Windup2=2.1f,Windup3=2.3f;
        public const float SagTime=1.1f,WindowTime=6,CrackedWindowTime=7,RiseTime=1.5f;
        // A reflector stays cocked this long after the hero steps off it.
        public const float ArmHold=.45f;
        public static float WaveTravel => (ReflectorRadius-WaveStart)/WaveSpeed;
        public static float ReturnTravel => (ReflectorRadius-FootRadius)/ReturnSpeed;
        // A ring puzzle every quarter of his health: at 75%, 50% and 25%.
        public const int Puzzles=CibariusRules.Puzzles;
        public static float Threshold(int puzzle) => CibariusRules.Threshold(puzzle);
        // On foot.
        public const float WalkSpeed=2.6f,RageWalkSpeed=4.1f,GatherSpeed=6,RageTime=12,WindowBonus=1.35f;
        // Rings the lowered bell hums: how far they run.
        public const float HumReach=7.5f;
        // Window bell: centre height and distance from the trunk axis.
        public const float BellLowHeight=1.25f,BellLowRadius=2.9f,BellCrackedRadius=3.5f,BellCrackedHeight=.75f,BellRadius=.95f;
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
        // Where the wave runs along the rim between two reflectors, 0..1 of the way.
        public static Vector3 Rim(Transform boss,int from,int to,float t)
        {
            Vector3 a=Direction(boss,from),b=Direction(boss,to);
            float turn=Vector3.SignedAngle(a,b,Vector3.up);
            var p=boss.position+Quaternion.AngleAxis(turn*t,Vector3.up)*a*ReflectorRadius;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        }

        // The boss stands at the end of the last floor of a mycelium stage.
        public static bool Hosts(SectorWorld world,RunFloorState floor) =>
            world && world.Layout!=null && floor.LocalFloor>=TowerRoute.FloorsPerStage && world.RoomBiome(world.Layout.End)==BiomeId.Mycelium;
    }
}
